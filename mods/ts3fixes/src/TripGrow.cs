using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Passport;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // What a Sim loses who changed age on a trip (docs/12248). All ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    // On the way home GameStates.ImportTravellingHousehold destroys the body that waited at home when the age differs, merges the
    // traveller into the description without a body, and PostTravelingFixUp makes the new body later. It gives that body the
    // inventory and the moodlets, and nothing else.
    //
    //   tripgrowwish  [115140-115142] the promised wishes (and all other wishes) come home; also for a Sim who joined abroad
    //   tripgrowpreg  [115143-115145] a pregnancy that began on the trip comes home, and the merge no longer throws
    //   tripgrowbed   [115146-115148] the bed, pet bowl or plant bowl of the old body belongs to the new one
    //
    // Other hooks on the same methods stack and do not depend on the order: vacexport (EaVacation.cs) makes a wish manager only on
    // the free vacation, tripimportguard (docs/2748) only catches what MergePregnancyInformation throws, the grave fixes
    // (docs/12222) handle those who died.
    public static partial class Fixes
    {
        const int kTgrWish = 115140, kTgrPreg = 115143, kTgrBed = 115146;
        const BindingFlags kTgrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). TgrDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool TgrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void TgrDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool TgrHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sTgrMomOccult = typeof(Pregnancy).GetField("mMomOccultType", kTgrAll);
        static readonly FieldInfo sTgrPromises = typeof(DnPExportData).GetField("mActiveDreams", kTgrAll);
        // Women whose pregnancy was handed over in this import; emptied at the end of the trip.
        static readonly List<SimDescription> sTgrMoms = new List<SimDescription>();

        static void ApplyTripGrow()
        {
            if (ShortcutOn("tripgrowwish") && TgrHave("tripgrowwish", sTgrPromises, "DnPExportData.mActiveDreams"))
                Patch(typeof(Sim), "SetupSelectableSimManagers", Type.EmptyTypes, typeof(TgrSelectHook), "SetupHook", "SetupOrig");
            if (ShortcutOn("tripgrowpreg") && TgrHave("tripgrowpreg", sTgrMomOccult, "Pregnancy.mMomOccultType"))
                Patch(typeof(SimDescription), "MergePregnancyInformation", new Type[] { typeof(SimDescription) }, typeof(TgrPregHook), "PregHook", "PregOrig");
            if (ShortcutOn("tripgrowpreg") || ShortcutOn("tripgrowbed"))
                Patch(typeof(GameStates), "PostTravelingFixUp", Type.EmptyTypes, typeof(TgrBackHook), "BackHook", "BackOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Unpack the stored wishes? EA does it itself in a travel world and for a passport Sim.
        internal static bool TgrUnpack(bool stored, bool hasManager, bool childOrAbove, bool travelling, bool travelWorld, bool passport)
        {
            return stored && !hasManager && childOrAbove && travelling && !travelWorld && !passport;
        }

        // Hand the pregnancy over as it is? Only where EA's merge would need a body that is not there.
        internal static bool TgrHand(bool hasBody, bool homePregnant, bool tripPregnant) { return !hasBody && !homePregnant && tripPregnant; }

        // ---- tripgrowwish ------------------------------------------------------------------------------------------------

        public class TgrSelectHook
        {
            public void SetupHook()
            {
                Sim s = (Sim)(object)this;
                try
                {
                    SimDescription d = s.SimDescription;
                    if (d != null && TgrUnpack(d.DnPExportData != null && sTgrPromises.GetValue(d.DnPExportData) != null, s.DreamsAndPromisesManager != null,
                            d.ChildOrAbove, GameStates.IsTravelling, GameUtils.IsAnyTravelBasedWorld(), Passport.IsPassportSim(d))
                        && TgrTry("tripgrowwish", kTgrWish))
                    {
                        s.SetUpDnPManagerFromExport();
                        TgrDone(s.DreamsAndPromisesManager != null, kTgrWish);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception)
                {
                    PatchCounters()[kTgrWish + 2]++;
                    try { s.NullDnPManager(); }  // EA then makes a fresh one
                    catch (ResetException) { throw; }
                    catch (Exception) { }
                }
                SetupOrig();
            }
            public void SetupOrig() { }  // receives Sim.SetupSelectableSimManagers
        }

        // ---- tripgrowpreg ------------------------------------------------------------------------------------------------

        // The imported Pregnancy becomes the one at home. The new body goes on with it by itself: Sim.OnCreation calls
        // Pregnancy.Continue, as for every pregnant Sim who arrives in a world.
        public class TgrPregHook
        {
            public void PregHook(SimDescription importedDescription)
            {
                try
                {
                    SimDescription d = (SimDescription)(object)this;
                    if (importedDescription != null && TgrHand(d.CreatedSim != null, d.Pregnancy != null, importedDescription.Pregnancy != null)
                        && TgrTry("tripgrowpreg", kTgrPreg))
                    {
                        d.Pregnancy = importedDescription.Pregnancy;
                        importedDescription.Pregnancy = null;  // EA disposes the import, and that would clear the pregnancy
                        sTgrMoms.Add(d);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTgrPreg + 2]++; }
                PregOrig(importedDescription);
            }
            public void PregOrig(SimDescription importedDescription) { }  // receives SimDescription.MergePregnancyInformation
        }

        // What EA's StartFromMerge also does and needs the body for: no birthday during a pregnancy, and the mother's life state.
        static void TgrMoms()
        {
            SimDescription[] moms = sTgrMoms.ToArray();
            sTgrMoms.Clear();
            foreach (SimDescription d in moms)
            {
                try
                {
                    Sim s = d.CreatedSim;
                    if (s == null || d.Pregnancy == null) { PatchCounters()[kTgrPreg + 2]++; continue; }
                    AgingManager.Singleton.CancelAgingAlarmsForSim(s);
                    if (s.OccultManager != null && (OccultTypes)sTgrMomOccult.GetValue(d.Pregnancy) == OccultTypes.None)
                        sTgrMomOccult.SetValue(d.Pregnancy, s.OccultManager.CurrentOccultTypes);
                    PatchCounters()[kTgrPreg + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTgrPreg + 2]++; }
            }
        }

        // ---- tripgrowbed -------------------------------------------------------------------------------------------------

        // The new body when this owner is the destroyed old body of a Sim who grew, else null.
        static Sim TgrHeir(Sim owner, List<SimDescription> grown)
        {
            if (owner == null || !owner.HasBeenDestroyed) return null;
            SimDescription d = owner.SimDescription;
            Sim s = d != null && grown.Contains(d) ? d.CreatedSim : null;
            return s != null && s != owner && !s.HasBeenDestroyed ? s : null;
        }

        // One object that fails is counted and does not stop the others.
        static void TgrBeds(List<SimDescription> grown)
        {
            foreach (Bed b in Sims3.Gameplay.Queries.GetObjects<Bed>())
            {
                try
                {
                    if (b.PartComp == null) continue;
                    foreach (BedData part in b.PartComp.PartDataList.Values)
                    {
                        Sim s = part == null ? null : TgrHeir(part.Owner, grown);
                        if (s == null || !TgrTry("tripgrowbed", kTgrBed)) continue;
                        // the bed listens to the household, and that is the same one
                        part.Owner = s;
                        if (s.Bed == null) s.Bed = b;
                        TgrDone(part.Owner == s, kTgrBed);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTgrBed + 2]++; }
            }
            foreach (PetBowl b in Sims3.Gameplay.Queries.GetObjects<PetBowl>())
            {
                try
                {
                    Sim old = b.Owner, s = TgrHeir(old, grown);
                    if (s == null || !TgrTry("tripgrowbed", kTgrBed)) continue;
                    b.RelinquishOwnership(old);
                    b.SetOwner(s);
                    TgrDone(b.Owner == s, kTgrBed);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTgrBed + 2]++; }
            }
            foreach (PlanterBowl b in Sims3.Gameplay.Queries.GetObjects<PlanterBowl>())
            {
                try
                {
                    Sim old = b.Owner, s = TgrHeir(old, grown);
                    if (s == null || !TgrTry("tripgrowbed", kTgrBed)) continue;
                    b.RelinquishOwnership(old);
                    b.SetOwner(s);
                    TgrDone(b.Owner == s, kTgrBed);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTgrBed + 2]++; }
            }
        }

        // The Sims who get a new body in this step (EA empties its list there).
        static List<SimDescription> TgrGrown()
        {
            List<SimDescription> r = new List<SimDescription>();
            FieldInfo f = typeof(GameStates).GetField("sTravelData", kTgrAll);
            object data = f == null ? null : f.GetValue(null);
            FieldInfo g = data == null ? null : data.GetType().GetField("mSimDescriptionAgedUpFixUp", kTgrAll);
            List<GameStates.SimRefreshData> list = g == null ? null : g.GetValue(data) as List<GameStates.SimRefreshData>;
            if (list != null) foreach (GameStates.SimRefreshData e in list) if (e != null && e.mInWorldDesc != null) r.Add(e.mInWorldDesc);
            return r;
        }

        public class TgrBackHook
        {
            public static List<SimDescription> BackHook()
            {
                List<SimDescription> grown = null;
                try { grown = TgrGrown(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTgrBed + 2]++; }
                List<SimDescription> r = BackOrig();
                try { TgrMoms(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTgrPreg + 2]++; }
                try { if (grown != null && grown.Count > 0) TgrBeds(grown); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTgrBed + 2]++; }
                return r;
            }
            public static List<SimDescription> BackOrig() { return null; }  // receives GameStates.PostTravelingFixUp
        }
    }
}
