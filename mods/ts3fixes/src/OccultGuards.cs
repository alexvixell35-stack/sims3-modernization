using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Rewards;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Three small EA guards on occult code (docs/2095), each its own switch, default off. [verified, decompiled]
    //
    // fairywingsnull (tuning kFairyWingsNull): OccultFairy.ShowHumanAndHideTrueForm calls mWings.Start() with no null
    //   test; its mirror HideHumanAndShowTrueForm has one. mWings is null when GrantWings took its StopWingEffect branch (no
    //   SupernaturalData) or VisualEffect.Create returned null. The NRE comes after SetHiddenFlags(Nothing) and before the
    //   Fairy Queen's hovering fairies, PlumbBob.ShowPlumbBob and CleanupFairyTrueFormFx: the active fairy's plumbbob stays
    //   hidden and the accessoryFairyTrueForm prop and its effect stay in the world. Fix: with mWings null, EA's steps run in
    //   EA's order with GrantWings() in place of mWings.Start() + AddHoveringFairies (GrantWings starts the wings and the
    //   queen's hovering fairies when it can; calling both would add the hovering alarm twice).
    //
    // ghostreturnalarm (tuning kGhostReturnAlarm): Urnstone.CreateAlarmReturnToGrave stores the ghost's "Return To Grave"
    //   alarm (MyGhost.AddAlarm: the global alarm manager, AlwaysPersisted) in mGhostAlarm, but the urn removes mGhostAlarm
    //   through its own RemoveAlarm, which goes to its lot's manager, and GhostToSim / GhostCleanup never remove it. After a
    //   resurrection (genie wish: GhostSpawn then GhostToSim, always; wand reanimate; Ambrosia on a spawned ghost) the alarm
    //   stays on the living Sim, keeps the destroyed urn alive through its delegate in the save, and fires up to 5 h later,
    //   pushing a MaxDeath ReturnToGrave (refused by Test unless the Sim is a ghost again). Fix: before EA's GhostToSim, a
    //   held handle the global manager knows (EA's own GetTimeLeft idiom from Urnstone.OnLoad) is removed through the
    //   resurrected Sim's RemoveAlarm (the global manager) and the field cleared.
    //
    // rewardoccultswap (tuning kRewardOccultSwap): RewardsManager.GiveRewards, case AddOccult, calls
    //   OccultManager.RemoveAllOccultTypes() and only then AddOccultType, which can fail (EA's CanAdd chain: a stylist's job
    //   target, the Proprietor role, an alien; for a vampire a ghost or a pregnant Sim; werewolf / witch / fairy without
    //   EP7). The Sim then loses its occult and gets none. Fix: before EA's body, an AddOccult reward whose add must fail is
    //   dropped from a copy of the list EA reads (the Sim keeps its occult); every other reward runs unchanged.
    //
    // Counters 10010-10019 (fixes-10010): fairywingsnull [10010] guarded (on), [10011] would (off), [10012] errors;
    // ghostreturnalarm [10013] alarms removed (on), [10014] would (off), [10015] errors; rewardoccultswap [10016] rewards
    // dropped (on), [10017] would (off), [10018] errors; 10019 spare.
    public static partial class Fixes
    {
        const int kOgWings = 10010, kOgWingsWould = 10011, kOgWingsErr = 10012, kOgGhost = 10013, kOgGhostWould = 10014,
            kOgGhostErr = 10015, kOgReward = 10016, kOgRewardWould = 10017, kOgRewardErr = 10018;
        static FieldInfo sOgWings, sOgOwner, sOgTrueVfx, sOgGhostAlarm;
        static string sOgWhy = "";

        static void ApplyOccultGuards()
        {
            sOgWings = typeof(OccultFairy).GetField("mWings", kInstAll);
            sOgOwner = typeof(OccultFairy).GetField("mOwningSim", kInstAll);
            sOgTrueVfx = typeof(OccultFairy).GetField("mVfxTrueFairyForm", kInstAll);
            sOgGhostAlarm = typeof(Urnstone).GetField("mGhostAlarm", kInstAll);
            if (sOgWings == null || sOgOwner == null || sOgTrueVfx == null) { sOgWhy += "fairy members not found; "; AppliedLog().Add("fairywingsnull: OccultFairy members not found, not patched"); }
            else Patch(typeof(OccultFairy), "ShowHumanAndHideTrueForm", Type.EmptyTypes, typeof(OgWingsHook), "ShowHook", "ShowOrig");
            if (sOgGhostAlarm == null) { sOgWhy += "Urnstone.mGhostAlarm not found; "; AppliedLog().Add("ghostreturnalarm: Urnstone.mGhostAlarm not found, not patched"); }
            else Patch(typeof(Urnstone), "GhostToSim", new Type[] { typeof(Sim), typeof(bool), typeof(bool) }, typeof(OgGhostHook), "GtsHook", "GtsOrig");
            Patch(typeof(RewardsManager), "GiveRewards", new Type[] { typeof(ArrayList), typeof(Sim), typeof(GameObject), typeof(List<IGameObject>),
                typeof(Opportunity), typeof(Origin), typeof(string).MakeByRefType(), typeof(bool), typeof(bool) }, typeof(OgRewardHook), "GiveHook", "GiveOrig");
        }

        public static string OccultGuardsCheck(string what)
        {
            int[] c = PatchCounters();
            return "occultguards " + what + ": hooks=" + (EpSwapCount(typeof(OgWingsHook)) + EpSwapCount(typeof(OgGhostHook)) + EpSwapCount(typeof(OgRewardHook)))
                + "/3 switches=" + (ShortcutOn("fairywingsnull") ? 1 : 0) + (ShortcutOn("ghostreturnalarm") ? 1 : 0) + (ShortcutOn("rewardoccultswap") ? 1 : 0)
                + " wings=" + c[kOgWings] + "/" + c[kOgWingsWould] + "/" + c[kOgWingsErr] + " ghost=" + c[kOgGhost] + "/" + c[kOgGhostWould] + "/" + c[kOgGhostErr]
                + " reward=" + c[kOgReward] + "/" + c[kOgRewardWould] + "/" + c[kOgRewardErr] + (sOgWhy.Length > 0 ? " note=" + sOgWhy : "");
        }

        // ---- fairywingsnull --------------------------------------------------------------------------------------------
        // true: EA's body must not run (the guarded steps ran instead)
        static bool OgWingsGuard(object fairy)
        {
            int[] c = PatchCounters();
            try
            {
                int act = OccultGuardsCore.Wings(ShortcutOn("fairywingsnull"), sOgWings.GetValue(fairy) == null);
                if (act == OccultGuardsCore.kWould) { c[kOgWingsWould]++; return false; }
                if (act != OccultGuardsCore.kFix) return false;
                OccultFairy f = (OccultFairy)fairy;
                Sim s = sOgOwner.GetValue(fairy) as Sim;
                if (s == null) return false;
                if (s.SimRoutingComponent != null) s.SimRoutingComponent.EnableDynamicFootprint();
                s.SetHiddenFlags(HiddenFlags.Nothing);
                f.GrantWings();
                if (s.IsActiveSim) PlumbBob.ShowPlumbBob();
                VisualEffect v = sOgTrueVfx.GetValue(fairy) as VisualEffect;
                if (v != null) v.Stop();
                f.CleanupFairyTrueFormFx();
                c[kOgWings]++;
                return true;
            }
            catch (Exception) { c[kOgWingsErr]++; return false; }
        }

        public class OgWingsHook
        {
            public void ShowHook() { if (!OgWingsGuard(this)) ShowOrig(); }
            public void ShowOrig() { } // receives OccultFairy.ShowHumanAndHideTrueForm's original body
        }

        // ---- ghostreturnalarm ------------------------------------------------------------------------------------------
        static void OgGhostAlarm(object urn, Sim sim)
        {
            int[] c = PatchCounters();
            try
            {
                AlarmHandle h = (AlarmHandle)sOgGhostAlarm.GetValue(urn);
                bool valid = h != AlarmHandle.kInvalidHandle;
                bool inGlobal = valid && AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes) > 0f;
                int act = OccultGuardsCore.GhostAlarm(ShortcutOn("ghostreturnalarm"), valid, inGlobal);
                if (act == OccultGuardsCore.kWould) { c[kOgGhostWould]++; return; }
                if (act != OccultGuardsCore.kFix) return;
                if (sim != null) sim.RemoveAlarm(h); else AlarmManager.Global.RemoveAlarm(h);
                sOgGhostAlarm.SetValue(urn, AlarmHandle.kInvalidHandle);
                c[kOgGhost]++;
            }
            catch (Exception) { c[kOgGhostErr]++; }
        }

        public class OgGhostHook
        {
            public void GtsHook(Sim sim, bool bResetAge, bool modifyHousehold) { OgGhostAlarm(this, sim); GtsOrig(sim, bResetAge, modifyHousehold); }
            public void GtsOrig(Sim sim, bool bResetAge, bool modifyHousehold) { } // receives Urnstone.GhostToSim's original body
        }

        // ---- rewardoccultswap ------------------------------------------------------------------------------------------
        // The list EA should read: the same list, or a copy without AddOccult rewards whose add must fail.
        static ArrayList OgRewardList(ArrayList list, Sim actor)
        {
            if (list == null || actor == null) return list;
            int[] c = PatchCounters();
            try
            {
                ArrayList keep = null;
                for (int i = 0; i < list.Count; i++)
                {
                    RewardInfo r = list[i] as RewardInfo;
                    bool drop = false;
                    if (r != null && r.mType == RewardType.AddOccult && actor.OccultManager != null && actor.SimDescription != null)
                    {
                        OccultTypes t = (OccultTypes)r.mGuid;
                        // EA skips the reward itself (nothing removed) when the Sim has the type or is the Grim Reaper
                        if (!actor.OccultManager.HasOccultType(t) && !(actor.Service is GrimReaper) && actor.OccultManager.HasAnyOccultType())
                        {
                            SimDescription sd = actor.SimDescription;
                            bool fail = OccultGuardsCore.AddWillFail((int)t, GameUtils.IsInstalled(ProductVersion.EP7), Stylist.IsStyleeJobTargetOfAnyStyler(actor),
                                sd.AssignedRole != null && sd.AssignedRole.Type == Role.RoleType.Proprietor, sd.IsAlien, sd.IsGhost, sd.IsPregnant);
                            if (fail)
                            {
                                if (ShortcutOn("rewardoccultswap")) { drop = true; c[kOgReward]++; }
                                else c[kOgRewardWould]++;
                            }
                        }
                    }
                    if (drop && keep == null) { keep = new ArrayList(list.Count); for (int j = 0; j < i; j++) keep.Add(list[j]); }
                    else if (!drop && keep != null) keep.Add(list[i]);
                }
                return keep ?? list;
            }
            catch (Exception) { c[kOgRewardErr]++; return list; }
        }

        public class OgRewardHook
        {
            public static bool GiveHook(ArrayList rewardsList, Sim Actor, GameObject Target, List<IGameObject> objectList, Opportunity opportunity,
                Origin origin, ref string rewardText, bool isPassport, bool isHost)
            {
                return GiveOrig(OgRewardList(rewardsList, Actor), Actor, Target, objectList, opportunity, origin, ref rewardText, isPassport, isHost);
            }
            public static bool GiveOrig(ArrayList rewardsList, Sim Actor, GameObject Target, List<IGameObject> objectList, Opportunity opportunity,
                Origin origin, ref string rewardText, bool isPassport, bool isHost)
            { return false; } // receives RewardsManager.GiveRewards's original body
        }
    }
}
