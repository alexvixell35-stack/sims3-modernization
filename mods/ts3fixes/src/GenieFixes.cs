using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Genies in the family and the town (docs/7201). Four switches, all ON by default. No tuning value changes. [verified, decompiled] each.
    //   ensorcelhomekeep [61030-61032] ensorcelling a Sim who lives alone gave up their home and destroyed their household. Both wait for them now.
    //   geniepanel       [61033-61035] a freed or born genie stays in the relationship panel while she is not in the world
    //   geniecureskin    [61036-61038] a cured genie gets back the skin shade EA lost, not the lightest one
    //   genierunclamp    [61039-61041] genies walk where every other Sim walks: very short routes, elevators, with a cane
    // 61042-61059 spare. Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kGeHome = 61030, kGePanel = 61033, kGeSkin = 61036, kGeRun = 61039;
        const float kGeBlue = 0.68f;  // the shade OccultGenie.OnAddition paints
        const BindingFlags kGeAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sGeOld = typeof(OccultGenie).GetField("mOldSkinToneIndex", kGeAll), sGeWho = typeof(SimWalkStyleRules).GetField("mRoutingSim", kGeAll);
        static readonly FieldInfo sGePanelSim = typeof(HudModel).GetField("mSavedCurrentSim", kGeAll);
        static Household sGeLoan;  // the household that lends its only Sim, during BuffEnsorcelled.OnAddition

        static bool GeAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // As GeAct, for a change that can fail: counts only "would". GeDone counts fixed, or errors when the changed state read back is not there.
        static bool GeTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void GeDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool GeHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        // Pure: the shade a cure should give. EA stored nothing for a genie made in CAS, born or restored, so her own shade is the answer. A genie with
        // exactly EA's painted shade and nothing stored may be the lightest human turned by an elixir: EA's 0 stays.
        internal static float GeShade(float stored, float now) { return stored != 0f || Math.Abs(now - kGeBlue) < 0.0005f ? stored : now; }

        static void ApplyGenieFixes()
        {
            if (ShortcutOn("ensorcelhomekeep"))
            {
                Patch(typeof(Household), "Remove", new Type[] { typeof(SimDescription), typeof(bool) }, typeof(GeRemoveHook), "RemoveHook", "RemoveOrig");
                Type[] buff = { typeof(BuffManager), typeof(BuffInstance), typeof(bool) };
                Patch(typeof(BuffEnsorcelled), "OnAddition", buff, typeof(GeSpellHook), "AddHook", "AddOrig");
                Patch(typeof(BuffEnsorcelled), "OnRemoval", new Type[] { typeof(BuffManager), typeof(BuffInstance) }, typeof(GeSpellHook), "EndHook", "EndOrig");
            }
            if (ShortcutOn("geniepanel") && GeHave("geniepanel", sGePanelSim, "HudModel.mSavedCurrentSim"))
                Patch(typeof(HudModel), "get_CurrentRelationships", Type.EmptyTypes, typeof(GePanelHook), "PanelHook", "PanelOrig");
            if (ShortcutOn("geniecureskin") && GeHave("geniecureskin", sGeOld, "OccultGenie.mOldSkinToneIndex"))
            {
                Patch(typeof(OccultGenie), "OnRemoval", new Type[] { typeof(SimDescription) }, typeof(GeCureHook), "CureHook", "CureOrig");
                Patch(typeof(OccultGenie), "MergeOccultData", new Type[] { typeof(OccultBaseClass) }, typeof(GeMergeHook), "MergeHook", "MergeOrig");
            }
            if (ShortcutOn("genierunclamp") && GeHave("genierunclamp", sGeWho, "SimWalkStyleRules.mRoutingSim"))
                Patch(typeof(SimWalkStyleRules), "PostProcessWalkStyle", new Type[] { typeof(Sim.WalkStyle), typeof(float) }, typeof(GeRunHook), "StyleHook", "StyleOrig");
        }

        // ---- ensorcelhomekeep ---------------------------------------------------------------------------------------------

        public class GeRemoveHook
        {
            public void RemoveHook(SimDescription simDescription, bool deleteHouseholdIfEmpty)
            {
                if (deleteHouseholdIfEmpty && sGeLoan != null && sGeLoan == (object)this) deleteHouseholdIfEmpty = false;  // as EA's own RemoveSimKeepHousehold
                RemoveOrig(simDescription, deleteHouseholdIfEmpty);
            }
            public void RemoveOrig(SimDescription simDescription, bool deleteHouseholdIfEmpty) { }
        }

        public class GeSpellHook
        {
            public void AddHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                Household h = bm.Actor.Household;
                if (h != null && !h.IsSpecialHousehold && h.AllSimDescriptions.Count == 1 && GeTry("ensorcelhomekeep", kGeHome)) sGeLoan = h;
                bool lent = sGeLoan != null;
                try { AddOrig(bm, bi, travelReaddition); }
                finally { sGeLoan = null; }
                if (lent) GeDone(Household.sHouseholdList.Contains(h), kGeHome);  // the emptied household still exists
            }
            public void AddOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { }

            // A household that is gone when the spell ends (a load removes empty ones, and saves made before this fix) is replaced by a new one.
            public void EndHook(BuffManager bm, BuffInstance bi)
            {
                Household made = null;
                BuffEnsorcelled.BuffInstanceEnsorcelled b = bi as BuffEnsorcelled.BuffInstanceEnsorcelled;
                try
                {
                    SimDescription d = bm.Actor.SimDescription;
                    Household h = b != null ? b.FromHousehold : null;
                    if (b != null && d.AssignedRole == null && d.CreatedByService == null && (h == null || (!h.IsTouristHousehold && !Household.sHouseholdList.Contains(h))) && GeTry("ensorcelhomekeep", kGeHome))
                    {
                        made = Household.Create();
                        made.Name = d.LastName;
                        b.FromHousehold = made;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGeHome + 2]++; }
                EndOrig(bm, bi);
                if (made == null) return;
                try
                {
                    if (made.AllSimDescriptions.Count > 0)
                    {
                        made.FindSuitableVirtualHome();
                        GeDone(made.VirtualLotHome != null || LotManager.AllHabitableShellLots.Count == 0, kGeHome);
                    }
                    else { b.FromHousehold = null; made.Destroy(); }  // EA's OnRemoval left early
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGeHome + 2]++; }
            }
            public void EndOrig(BuffManager bm, BuffInstance bi) { }
        }

        // ---- geniepanel -----------------------------------------------------------------------------------------------------

        // EA hides a genie without a Sim object, meant for the one in the lamp. True for a genie who has no lamp.
        static bool GeFree(SimDescription d)
        {
            if (d == null || !d.IsGenie || d.CreatedSim != null || d.OccultManager == null) return false;
            OccultGenie o = d.OccultManager.GetOccultType(OccultTypes.Genie) as OccultGenie;
            return o != null && !o.IsTiedToLamp && d.Marryable;
        }

        // Adds what EA left out. Also called by the forced repro.
        public static void GePanel(Dictionary<IMiniSimDescription, IRelationship> all, Sim s)
        {
            foreach (Relationship r in s.SocialComponent.Relationships)
            {
                SimDescription d = r.GetOtherSimDescription(s.SimDescription);
                if (!GeFree(d) || !d.IsValidDescription || (d.Household != null && d.Household.IsPreviousTravelerHousehold) || !d.CASGenealogy.IsAlive() || all.ContainsKey(d)) continue;
                if (GeTry("geniepanel", kGePanel)) { all.Add(d, new HudModel.UIRelationship(r, s)); GeDone(all.ContainsKey(d), kGePanel); }
            }
        }

        public class GePanelHook
        {
            public Dictionary<IMiniSimDescription, IRelationship> PanelHook()
            {
                Dictionary<IMiniSimDescription, IRelationship> all = PanelOrig();
                try
                {
                    Sim s = sGePanelSim.GetValue(this) as Sim;
                    if (all != null && s != null && s.SocialComponent != null && PlumbBob.SelectedActor != null && !Sims3.Gameplay.GameStates.IsTravelling) GePanel(all, s);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGePanel + 2]++; }
                return all;
            }
            public Dictionary<IMiniSimDescription, IRelationship> PanelOrig() { return null; }
        }

        // ---- geniecureskin --------------------------------------------------------------------------------------------------

        public class GeCureHook
        {
            public void CureHook(SimDescription simDes)
            {
                float shade = 0f;
                bool set = false;
                try
                {
                    float stored = (float)sGeOld.GetValue(this);
                    shade = GeShade(stored, simDes.SkinToneIndex);
                    if (shade != stored && GeTry("geniecureskin", kGeSkin)) { sGeOld.SetValue(this, shade); set = true; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGeSkin + 2]++; }
                CureOrig(simDes);
                if (!set) return;
                Sims3.SimIFace.CAS.SimOutfit o = simDes.GetOutfit(Sims3.SimIFace.CAS.OutfitCategories.Everyday, 0);
                GeDone(o != null && Math.Abs(o.SkinToneIndex - shade) < 0.005f, kGeSkin);  // EA paints the outfits
            }
            public void CureOrig(SimDescription simDes) { }
        }

        public class GeMergeHook
        {
            // The occult is added again (a birthday): the new object takes over the lamp, the summoner and the magic points, now the shade as well.
            public void MergeHook(OccultBaseClass oldOccult)
            {
                MergeOrig(oldOccult);
                try
                {
                    float was = (float)sGeOld.GetValue(oldOccult);
                    if (was != 0f && was != (float)sGeOld.GetValue(this) && GeTry("geniecureskin", kGeSkin)) { sGeOld.SetValue(this, was); GeDone((float)sGeOld.GetValue(this) == was, kGeSkin); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGeSkin + 2]++; }
            }
            public void MergeOrig(OccultBaseClass oldOccult) { }
        }

        // ---- genierunclamp ----------------------------------------------------------------------------------------------------

        // The clamps EA's early return jumps over.
        static bool GeMustWalk(Sim s, float distance)
        {
            if (Cane.SimRequiresCaneWalk(s, Sim.WalkStyle.Run)) return true;
            PortalAction p = s.RoutingComponent.GetCurrentRouteAction() as PortalAction;
            if (p != null && p.PortalObject is IElevatorObject) return true;
            return distance <= SimWalkStyleRules.CalculateMinimumLengthRouteForWalkstyle(Sim.WalkStyle.GenieRun, s);
        }

        public class GeRunHook
        {
            public Sim.WalkStyle StyleHook(Sim.WalkStyle style, float fDistance)
            {
                Sim.WalkStyle r = StyleOrig(style, fDistance);
                if (r != Sim.WalkStyle.GenieRun) return r;
                try
                {
                    Sim s = sGeWho.GetValue(this) as Sim;
                    if (s == null || !GeMustWalk(s, fDistance) || !GeTry("genierunclamp", kGeRun)) return r;
                    r = StyleOrig(Sim.WalkStyle.Walk, fDistance);  // EA's rules for a walking Sim
                    GeDone(r != Sim.WalkStyle.GenieRun, kGeRun);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kGeRun + 2]++; }
                return r;
            }
            public Sim.WalkStyle StyleOrig(Sim.WalkStyle style, float fDistance) { return style; }
        }
    }
}
