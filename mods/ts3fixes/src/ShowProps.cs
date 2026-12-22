using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Misc;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // Showtime props: ring of fire, stage kit, Box of Mystery; and a birthday that can stop the game
    // (docs/8600). Five switches, all ON by default. No tuning value changes. [verified, decompiled]. Counters are
    // would / fixed / errors.
    //
    //   ringfirecancel    [73000-73002] a cancelled ring of fire trick ends at once, without a hang or a forced failure
    //   ageswapyield      [73003-73005] a birthday whose new body is not ready waits tick by tick, also for a Sim who is to stop
    //   stagekitlights    [73006-73008] the lights and speakers of the stage kit are switched off before new ones start
    //   boxwoohoostuck    [73009-73011] a partner in the Box of Mystery comes out when the other Sim is reset
    //   hiredsingerkit    [73012-73014] a hired singer goes on singing in a room with a stage kit
    public static partial class Fixes
    {
        const int kShpRing = 73000, kShpAge = 73003, kShpKit = 73006, kShpBox = 73009, kShpHired = 73012;
        const BindingFlags kShpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). ShpDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool ShpTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ShpDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool ShpHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sShpTime = typeof(GiantRingOfFire).GetField("kTimeToPerform", kShpAll), sShpCheck = typeof(GiantRingOfFire).GetField("kPossibleFailureOccurrence", kShpAll),
            sShpFire = typeof(GiantRingOfFire).GetField("kChanceOfCatchingFire", kShpAll), sShpPenalty = typeof(GiantRingOfFire).GetField("kFailPMPenalty", kShpAll), sShpBonus = typeof(GiantRingOfFire).GetField("kSuccessPMBonus", kShpAll),
            sShpFoot = typeof(GiantRingOfFire).GetField("FootprintPathingHash", kShpAll), sShpChance = typeof(GiantRingOfFire.PerformOn).GetField("ChanceOfFailure", kShpAll),
            sShpClumsy = typeof(GiantRingOfFire.PerformOn).GetField("kClumsyFailureMultiplier", kShpAll), sShpUnlucky = typeof(GiantRingOfFire.PerformOn).GetField("kUnluckyFailureMultiplier", kShpAll);
        static readonly MethodInfo sShpFailFx = typeof(GiantRingOfFire.PerformOn).GetMethod("StartFailStageEffect", kShpAll);
        static readonly FieldInfo sShpTaskSim = typeof(SimBuilderTask).GetField("SimDescription", kShpAll);
        static readonly FieldInfo sShpCone = typeof(FrontStageKit).GetField("mVfxLightCone", kShpAll), sShpSpeaker = typeof(FrontStageKit).GetField("mVfxSpeakers", kShpAll);
        static readonly FieldInfo sShpSongKit = typeof(SingerCareer.PerformSong).GetField("mFrontStageKit", kShpAll);

        static void ApplyShowProps()
        {
            if (ShortcutOn("ringfirecancel") && ShpHave("ringfirecancel", sShpTime, "GiantRingOfFire.kTimeToPerform") && ShpHave("ringfirecancel", sShpCheck, "GiantRingOfFire.kPossibleFailureOccurrence")
                && ShpHave("ringfirecancel", sShpFire, "GiantRingOfFire.kChanceOfCatchingFire") && ShpHave("ringfirecancel", sShpPenalty, "GiantRingOfFire.kFailPMPenalty") && ShpHave("ringfirecancel", sShpBonus, "GiantRingOfFire.kSuccessPMBonus")
                && ShpHave("ringfirecancel", sShpFoot, "GiantRingOfFire.FootprintPathingHash") && ShpHave("ringfirecancel", sShpChance, "PerformOn.ChanceOfFailure") && ShpHave("ringfirecancel", sShpClumsy, "PerformOn.kClumsyFailureMultiplier")
                && ShpHave("ringfirecancel", sShpUnlucky, "PerformOn.kUnluckyFailureMultiplier") && ShpHave("ringfirecancel", sShpFailFx, "PerformOn.StartFailStageEffect"))
                Patch(typeof(GiantRingOfFire.PerformOn), "Run", Type.EmptyTypes, typeof(ShpRingHook), "RunHook", "RunOrig");
            if (ShortcutOn("ageswapyield") && ShpHave("ageswapyield", sSbtDone, "SimBuilderTask.Done") && ShpHave("ageswapyield", sShpTaskSim, "SimBuilderTask.SimDescription"))
                Patch(typeof(SimBuilderTask), "SwapModel", Type.EmptyTypes, typeof(ShpAgeHook), "SwapHook", "SwapOrig");
            if (ShortcutOn("stagekitlights") && ShpHave("stagekitlights", sShpCone, "FrontStageKit.mVfxLightCone") && ShpHave("stagekitlights", sShpSpeaker, "FrontStageKit.mVfxSpeakers"))
            {
                Patch(typeof(FrontStageKit), "StartSpotLightFX", new Type[] { typeof(string) }, typeof(ShpKitHook), "LightHook", "LightOrig");
                Patch(typeof(FrontStageKit), "StartSpeakersFX", new Type[] { typeof(string) }, typeof(ShpKitHook), "SpeakerHook", "SpeakerOrig");
            }
            if (ShortcutOn("boxwoohoostuck"))
                Patch(typeof(BoxOfMystery.WooHooInBoxOfMystery), "Cleanup", Type.EmptyTypes, typeof(ShpBoxHook), "CleanupHook", "CleanupOrig");
            if (ShortcutOn("hiredsingerkit") && ShpHave("hiredsingerkit", sShpSongKit, "SingerCareer+PerformSong.mFrontStageKit"))
                Patch(typeof(SingerCareer.PerformSong), "AnimationFinishedCallback", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(ShpSongHook), "PartHook", "PartOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // How long until the next look for a failure: a full step, or what is left of the trick.
        internal static float ShpStep(float step, float total, float gone) { return step > total - gone ? total - gone : step; }

        // ---- ringfirecancel ------------------------------------------------------------------------------------------------

        public class ShpRingHook
        {
            public bool RunHook()
            {
                GiantRingOfFire.PerformOn i = (GiantRingOfFire.PerformOn)(object)this;
                Sim a = i.Actor;
                if (!ShortcutOn("ringfirecancel"))
                {
                    bool r = RunOrig();
                    if (a.HasExitReason(ExitReason.Default)) PatchCounters()[kShpRing]++;
                    return r;
                }
                // EA's action, with one change: the wait says when the Sim is to stop, and then the trick is over. EA goes on
                // waiting, which returns at once without letting a tick pass, until a failure is rolled or for ever.
                GiantRingOfFire ring = i.Target;
                GiantRingOfFire.Trick which = ((GiantRingOfFire.PerformOn.Definition)i.InteractionDefinition).SelectedTrick;
                if (!a.RouteToSlot(ring, Slot.RoutingSlot_0)) return false;
                ring.EnableFootprint((uint)sShpFoot.GetValue(null));
                bool mine = !ring.IsActorUsingMe(a);
                i.StandardEntry(mine);
                i.BeginCommodityUpdates();
                i.EnterStateMachine("GiantRingOfFire", "EnterPerformOn", "x");
                i.SetActor("ringoffire", ring);
                i.AddOneShotScriptEventHandler(101u, i.StartFireCallback);
                i.AddOneShotScriptEventHandler(102u, i.StopFireCallback);
                PerformanceArtistCareer job = a.Occupation as PerformanceArtistCareer;
                ring.SetGeometryState(job.IsPerformingAShow ? "WithoutStand" : "matWithoutStand");
                if (job.StagePerformingOn != null) job.StagePerformingOn.PostEvent(ShowEventType.kShowEffect5);
                PerformanceTricks trick = which == GiantRingOfFire.Trick.None ? PerformanceTricks.GiantRingOfFireTrick1 : GiantRingOfFire.GetPerformanceTricksFromRingofFireTrickType(which);
                if (which != GiantRingOfFire.Trick.None) i.AnimateSim(which.ToString());
                DateAndTime start = SimClock.CurrentTime();
                float total = (float)sShpTime.GetValue(null), step = (float)sShpCheck.GetValue(null);
                bool done = true, failed = false;
                while (done && !failed && SimClock.ElapsedTime(TimeUnit.Minutes, start) < total)
                {
                    done = i.DoTimedLoop(ShpStep(step, total, SimClock.ElapsedTime(TimeUnit.Minutes, start)), ExitReason.Default);
                    if (done && !a.BuffManager.HasElement(BuffNames.BornToDoThis)) failed = RandomUtil.RandomChance01(ShpFailChance(a));
                }
                if (failed)
                {
                    if (job.StagePerformingOn != null) i.AddOneShotScriptEventHandler(301u, (SacsEventHandler)Bind(typeof(SacsEventHandler), i, sShpFailFx));
                    i.AnimateSim(RandomUtil.RandomChance01((float)sShpFire.GetValue(null)) ? "CaughtFireEmbarassed" : "Stumble");
                    if (!a.BuffManager.HasElement(BuffNames.Embarrassed)) a.BuffManager.AddElement(BuffNames.Embarrassed, PerformanceCareer.kEmbarrassedBuffAffect, PerformanceCareer.kEmbarrassedBuffDuration, Origin.FromPublicFailure);
                    if (job.StagePerformingOn != null) job.UpdateXp(GiantRingOfFire.kXPforFailingTrick);
                    PerformanceMeter.AddPerformanceProgress(a, 0f - (float)sShpPenalty.GetValue(null), trick, i.Autonomous);
                    i.EndCommodityUpdates(true);
                    i.StandardExit();
                    EventTracker.SendEvent(new PerformanceCareerEvent(EventTypeId.kPerformedTrick, a, trick, false));
                    return true;
                }
                i.AnimateSim("ClimbOutAndExit");
                if (done)
                {
                    PerformanceMeter.AddPerformanceProgress(a, (float)sShpBonus.GetValue(null), trick, i.Autonomous);
                    if (job.StagePerformingOn != null) job.UpdateXp(GiantRingOfFire.kXPforTrick);
                }
                else PatchCounters()[kShpRing + 1]++;
                i.EndCommodityUpdates(done);
                i.StandardExit(mine, mine);
                ring.DisableFootprint((uint)sShpFoot.GetValue(null));
                if (done) EventTracker.SendEvent(new PerformanceCareerEvent(EventTypeId.kPerformedTrick, a, trick, true));
                return done;
            }
            public bool RunOrig() { return false; }
        }

        static float ShpFailChance(Sim a)
        {
            float c = ((float[])sShpChance.GetValue(null))[a.SkillManager.GetSkillLevel(SkillNames.PerformanceArtist)];
            if (a.TraitManager.HasElement(TraitNames.Clumsy)) c *= (float)sShpClumsy.GetValue(null);
            if (a.TraitManager.HasElement(TraitNames.Unlucky)) c *= (float)sShpUnlucky.GetValue(null);
            return c + a.OccupationAsPerformanceCareer.ChanceOfHeckleFail;
        }

        // ---- ageswapyield --------------------------------------------------------------------------------------------------

        public class ShpAgeHook
        {
            public void SwapHook()
            {
                bool hit = false;
                try
                {
                    Sim s = ((SimDescription)sShpTaskSim.GetValue(this)).CreatedSim;
                    // EA waits with WaitForExitReason, which does not wait at all while the Sim has a reason to stop: the task that
                    // builds the new body then never gets a turn. Here a tick passes in every round.
                    while (s != null && !(bool)sSbtDone.GetValue(this))
                    {
                        if (s.HasExitReason(ExitReason.Default) && !hit)
                        {
                            hit = true;
                            if (!ShpTry("ageswapyield", kShpAge)) break;
                        }
                        Simulator.Sleep(1u);
                    }
                    if (hit && ShortcutOn("ageswapyield")) ShpDone((bool)sSbtDone.GetValue(this), kShpAge);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShpAge + 2]++; }
                SwapOrig();
            }
            public void SwapOrig() { }
        }

        // ---- stagekitlights ------------------------------------------------------------------------------------------------

        // Switches off what still runs, with EA's own method, before EA overwrites it.
        static void ShpKitStop(FrontStageKit kit, FieldInfo f)
        {
            try
            {
                bool any = false;
                foreach (VisualEffect v in (VisualEffect[])f.GetValue(kit)) any |= v != null;
                if (!any || !ShpTry("stagekitlights", kShpKit)) return;
                if (f == sShpCone) kit.StopSpotLightFX(); else kit.StopSpeakersFX();
                any = false;
                foreach (VisualEffect v in (VisualEffect[])f.GetValue(kit)) any |= v != null;
                ShpDone(!any, kShpKit);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kShpKit + 2]++; }
        }

        public class ShpKitHook
        {
            public void LightHook(string fxName) { ShpKitStop((FrontStageKit)(object)this, sShpCone); LightOrig(fxName); }
            public void LightOrig(string fxName) { }
            public void SpeakerHook(string fxName) { ShpKitStop((FrontStageKit)(object)this, sShpSpeaker); SpeakerOrig(fxName); }
            public void SpeakerOrig(string fxName) { }
        }

        // ---- boxwoohoostuck ------------------------------------------------------------------------------------------------

        public class ShpBoxHook
        {
            public void CleanupHook()
            {
                try
                {
                    BoxOfMystery.WooHooInBoxOfMystery i = (BoxOfMystery.WooHooInBoxOfMystery)(object)this, mate = i.mLinkedInstance;
                    // cut off in the middle: the partner waits for this flag, which only the end of the animation takes down
                    if (mate != null && mate.mAnimating && ShpTry("boxwoohoostuck", kShpBox)) { mate.mAnimating = false; ShpDone(true, kShpBox); }
                    if (i.StandardEntryCalled && !i.StandardExitCalled && i.Actor != null && !i.Actor.HasBeenDestroyed && ShortcutOn("boxwoohoostuck")) i.Actor.SetOpacity(1f, 0f);  // as at EA's end
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShpBox + 2]++; }
                CleanupOrig();
            }
            public void CleanupOrig() { }
        }

        // ---- hiredsingerkit ------------------------------------------------------------------------------------------------

        public class ShpSongHook
        {
            public void PartHook(StateMachineClient smc, IEvent evt)
            {
                object kit = null;
                try
                {
                    Sim a = ((InteractionInstance)(object)this).InstanceActor;
                    // EA asks the singer's career for its stage when there is a kit; a singer who came by phone has no such career
                    if (!(a.Occupation is SingerCareer) && a.Service is Singer && sShpSongKit.GetValue(this) != null && ShpTry("hiredsingerkit", kShpHired)) { kit = sShpSongKit.GetValue(this); sShpSongKit.SetValue(this, null); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShpHired + 2]++; }
                if (kit == null) { PartOrig(smc, evt); return; }
                try { PartOrig(smc, evt); PatchCounters()[kShpHired + 1]++; }
                finally { sShpSongKit.SetValue(this, kit); }  // needed at the end of the song
            }
            public void PartOrig(StateMachineClient smc, IEvent evt) { }
        }
    }
}
