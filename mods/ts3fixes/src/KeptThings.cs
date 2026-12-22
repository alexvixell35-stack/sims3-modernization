using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // What is yours stays yours (docs/11304). Five switches, ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   littermomkeep    [100070-100072] the mother of a neighbour's litter who has moved in with the player is not deleted
    //   scavengerkeep    [100073-100075] what was picked up during a scavenger hunt stays with the Sim
    //   holidayselect    [100076-100078] when the parents leave on holiday the game stays with the Sim being played
    //   stallionrefresh  [100079-100081] the studs at the equestrian centre change like the horses for sale
    //   mayordispose     [100082-100084] the mayor made for one award ceremony does not stay in the save
    public static partial class Fixes
    {
        const int kKepMom = 100070, kKepFind = 100073, kKepPlay = 100076, kKepStud = 100079, kKepMayor = 100082;
        const BindingFlags kKepAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). KepDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool KepTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void KepDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool KepHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sKepLitter = typeof(PetAdoption).GetField("sNeighborAdoption", kKepAll), sKepMom = typeof(PetAdoption.NeighborAdoption).GetField("mMother", kKepAll), sKepDrop = typeof(PetAdoption.NeighborAdoption).GetField("mNeedToRemoveMomAfterAdoption", kKepAll);
        static readonly FieldInfo sKepPlaced = typeof(ScavengerOpportunity).GetField("mObjectsAdded", kKepAll), sKepParents = typeof(FreeVacationPickupSituation).GetField("mParentSituation", kKepAll), sKepCount = typeof(PetAdoption).GetField("kRefreshNumber", kKepAll), sKepMan = typeof(CityHall).GetField("mNPCMayor", kKepAll);

        static void ApplyKeptThings()
        {
            if (ShortcutOn("littermomkeep") && KepHave("littermomkeep", sKepLitter, "PetAdoption.sNeighborAdoption") && KepHave("littermomkeep", sKepMom, "NeighborAdoption.mMother") && KepHave("littermomkeep", sKepDrop, "NeighborAdoption.mNeedToRemoveMomAfterAdoption"))
            {
                Patch(typeof(PetAdoption.NeighborAdoption), "CheckRemoveMom", Type.EmptyTypes, typeof(KepMomHook), "MomHook", "MomOrig");
                Patch(typeof(PetAdoption), "CheckRemoveAdoptionPetOnBecameSelectable", new Type[] { typeof(SimDescription) }, typeof(KepJoinHook), "JoinHook", "JoinOrig");  // for littermomkeep
            }
            if (ShortcutOn("scavengerkeep") && KepHave("scavengerkeep", sKepPlaced, "ScavengerOpportunity.mObjectsAdded")) Patch(typeof(ScavengerOpportunity), "Cleanup", new Type[] { typeof(bool) }, typeof(KepFindHook), "EndHook", "EndOrig");
            if (ShortcutOn("holidayselect") && KepHave("holidayselect", sKepParents, "FreeVacationPickupSituation.mParentSituation")) Patch(typeof(FreeVacationPickupSituation), "Dispose", Type.EmptyTypes, typeof(KepPlayHook), "LeaveHook", "LeaveOrig");
            if (ShortcutOn("stallionrefresh") && KepHave("stallionrefresh", sKepCount, "PetAdoption.kRefreshNumber")) Patch(typeof(PetAdoption), "RefreshCallBack", Type.EmptyTypes, typeof(KepStudHook), "NightHook", "NightOrig");
            if (ShortcutOn("mayordispose") && KepHave("mayordispose", sKepMan, "CityHall.mNPCMayor")) Patch(typeof(CityHall), "GreatSuccessCelebrationCleanup", Type.EmptyTypes, typeof(KepMayorHook), "EndHook", "EndOrig");
            if (ShortcutOn("trainboost")) ApplyTrainBoostStore();  // TrainBoost.cs
        }

        // ---- littermomkeep ---------------------------------------------------------------------------------------------------

        static bool KepOwn(SimDescription d) { return d != null && (d.Household != null && d.Household.IsActive || d.CreatedSim != null && d.CreatedSim.IsSelectable); }

        // The mother is to be deleted with the litter, but she belongs to the player. True: she stays from now on.
        static bool KepSave(PetAdoption.NeighborAdoption n)
        {
            if (n == null || !(bool)sKepDrop.GetValue(n) || !KepOwn((SimDescription)sKepMom.GetValue(n)) || !KepTry("littermomkeep", kKepMom)) return false;
            n.ReserveMom();  // EA's own "keep her", saved with the game
            KepDone(!(bool)sKepDrop.GetValue(n), kKepMom);
            return true;
        }

        public class KepMomHook
        {
            public void MomHook()
            {
                try { KepSave((PetAdoption.NeighborAdoption)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKepMom + 2]++; }
                MomOrig();  // does nothing for a mother who is kept
            }
            public void MomOrig() { }
        }

        public class KepJoinHook
        {
            // EA asks here for the pups only. Marked now, she is safe also when the player goes on to another household within the three days.
            public static void JoinHook(SimDescription pet)
            {
                try
                {
                    PetAdoption.NeighborAdoption n = (PetAdoption.NeighborAdoption)sKepLitter.GetValue(null);
                    if (n != null && pet != null && sKepMom.GetValue(n) == pet && ShortcutOn("littermomkeep")) KepSave(n);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKepMom + 2]++; }
                JoinOrig(pet);
            }
            public static void JoinOrig(SimDescription pet) { }
        }

        // ---- scavengerkeep ---------------------------------------------------------------------------------------------------

        // Was this find picked up? In a pocket or the family's store, or collected and laid out again.
        static bool KepTaken(ObjectGuid id)
        {
            IScriptProxy p = Simulator.GetProxy(id);
            IGameObject o = p != null ? p.Target as IGameObject : null;
            if (o == null) return false;
            RockGemMetalBase stone = o as RockGemMetalBase;
            return o.InInventory || stone != null && stone.Collected;
        }

        public class KepFindHook
        {
            public void EndHook(bool bSuccess)
            {
                try
                {
                    List<ObjectGuid> placed = (List<ObjectGuid>)sKepPlaced.GetValue(this);
                    if (placed != null && placed.Exists(KepTaken) && KepTry("scavengerkeep", kKepFind))
                    {
                        placed.RemoveAll(KepTaken);
                        KepDone(!placed.Exists(KepTaken), kKepFind);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKepFind + 2]++; }
                EndOrig(bSuccess);
            }
            public void EndOrig(bool bSuccess) { }
        }

        // ---- holidayselect ---------------------------------------------------------------------------------------------------

        // Who should be played once the parents are gone; null: EA's choice.
        static Sim KepNext(FreeVacationPickupSituation s)
        {
            if (s.ParentSituationIsCancelled || s.Car == null || s.Adults == null) return null;
            Sim now = PlumbBob.SelectedActor;
            if (now != null && now.IsInActiveHousehold && !s.Adults.Contains(now)) return now;
            ParentsLeavingTownSituation p = (ParentsLeavingTownSituation)sKepParents.GetValue(s);
            if (p != null && p.Teens != null) foreach (Sim t in p.Teens) if (t != null && !t.HasBeenDestroyed && t.IsSelectable && !s.Adults.Contains(t)) return t;
            return null;
        }

        public class KepPlayHook
        {
            public void LeaveHook()
            {
                Sim next = null;
                try { next = KepNext((FreeVacationPickupSituation)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKepPlay + 2]++; }
                LeaveOrig();
                try
                {
                    if (next == null || next.HasBeenDestroyed || PlumbBob.SelectedActor == next || !KepTry("holidayselect", kKepPlay)) return;
                    PlumbBob.SelectActor(next);
                    KepDone(PlumbBob.SelectedActor == next, kKepPlay);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKepPlay + 2]++; }
            }
            public void LeaveOrig() { }
        }

        // ---- stallionrefresh -------------------------------------------------------------------------------------------------

        // The fathers of foals that are not born yet: the birth looks for the father in the pool.
        static List<ulong> KepFathers()
        {
            List<ulong> l = new List<ulong>();
            foreach (Household h in Household.sHouseholdList) foreach (SimDescription d in h.AllSimDescriptions) if (d.IsHorse && d.Pregnancy != null && d.Pregnancy.DadDescriptionId != 0) l.Add(d.Pregnancy.DadDescriptionId);
            return l;
        }

        // How many go tonight: EA's number, or all when there are not more. Also used by the check.
        internal static int KepGo(int pool, int number, int free) { int n = pool > number ? number : pool; return n < free ? n : free; }

        public class KepStudHook
        {
            public static void NightHook()
            {
                NightOrig();
                try
                {
                    PetPool pool;
                    if (!PetPoolManager.TryGetPetPool(PetPoolType.Stallion, out pool, false)) return;
                    List<ulong> fathers = KepFathers();
                    List<SimDescription> free = new List<SimDescription>();
                    foreach (SimDescription d in PetPoolManager.GetPetsByType(PetPoolType.Stallion) ?? free) if (!fathers.Contains(d.SimDescriptionId)) free.Add(d);
                    int[] range = (int[])sKepCount.GetValue(null);  // the numbers of the four pools EA refreshes
                    int before = pool.GetPoolSize(), go = KepGo(before, RandomUtil.GetInt(range[0], range[1]), free.Count);
                    if (go == 0 || !KepTry("stallionrefresh", kKepStud)) return;
                    for (int i = 0; i < go; i++)
                    {
                        SimDescription d = RandomUtil.GetRandomObjectFromList(free);
                        free.Remove(d);
                        PetPoolManager.RemovePet(PetPoolType.Stallion, d, true);  // true: EA fills the pool again, a horse at a time
                    }
                    KepDone(pool.GetPoolSize() == before - go, kKepStud);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKepStud + 2]++; }
            }
            public static void NightOrig() { }
        }

        // ---- mayordispose ----------------------------------------------------------------------------------------------------

        // Nobody would miss him: still in the hidden household, no partner, no children, and an acquaintance at most.
        static bool KepStranger(SimDescription d)
        {
            if (d == null || d.Household == null || d.Household != Household.NpcHousehold || d.Partner != null || d.IsPregnant || d.AssignedRole != null || d.Genealogy != null && d.Genealogy.Children.Count > 0) return false;
            foreach (Relationship r in Relationship.Get(d)) if (r.LTR.CurrentLTR != LongTermRelationshipTypes.Stranger && r.LTR.CurrentLTR != LongTermRelationshipTypes.Acquaintance) return false;
            return true;
        }

        public class KepMayorHook
        {
            // EA destroys the Sim here and leaves his description, clothes and relationships in the household of the services.
            public void EndHook()
            {
                SimDescription d = null;
                try { Sim m = (Sim)sKepMan.GetValue(this); d = m != null ? m.SimDescription : null; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKepMayor + 2]++; }
                EndOrig();
                try
                {
                    if (d == null || !KepStranger(d) || !KepTry("mayordispose", kKepMayor)) return;
                    ulong id = d.SimDescriptionId;
                    d.Household.Remove(d);
                    d.Dispose(true, false, false, false, true);  // as EA does with the babysitters of the day care
                    KepDone(SimDescription.Find(id) == null, kKepMayor);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKepMayor + 2]++; }
            }
            public void EndOrig() { }
        }

        internal static bool KepRows() { return KepGo(8, 2, 8) == 2 && KepGo(2, 3, 2) == 2 && KepGo(8, 3, 1) == 1 && KepGo(0, 3, 0) == 0; }
    }
}
