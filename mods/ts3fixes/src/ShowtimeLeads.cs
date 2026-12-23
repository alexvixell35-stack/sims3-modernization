using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Showtime leftover leads (docs/2365), three EA bug fixes, each its own switch, all off by default and swapped only when
    // the switch is True at load (ApplyTuned).
    //
    // stagelightstuck (kStageLightStuck): StageLightObject.StartSequence(bool) [verified, decompiled] waits
    //   `while (mTransitioning) Sleep(1)` with no exit, sets the flag, runs two RequestState calls (SetMotion passes
    //   Yield true) and clears it at the end with no finally. A Sim reset while the sequence is yielded leaves the flag
    //   true; DoReset does not clear it and the field is saved. Then TurnOnOff stays greyed ("light is transitioning")
    //   and every later StartSequence spins for good. Fix: a flag set while no StartSequence of this session runs on the
    //   light is stale and cleared; the wait is capped (ShowtimeLeadsCore.kLightWaitCap); EA's sequence runs inside a
    //   finally that clears the flag when it did not return. A sequence that returns is EA's, unchanged.
    //   Counters: [12760] stale flags cleared at entry, [12761] waits capped, [12762] flags cleared after an interrupted
    //   sequence, [16336] would clear a stale flag (switch off, EA's wait kept), [16337] errors of the entry test.
    // magicvolunteerwait (kMagicVolunteerWait): MagicianCareer+MagicianStageTricks.Run waits
    //   `while (!VolunteerSim.InteractionQueue.IsInteractionQueueEmpty()) { Sleep(0); CancelAllInteractions(); }` with no
    //   exit and no cap, and throws when the volunteer is destroyed. Fix: the hook makes EA's own volunteer pick first (same
    //   calls in the same order, so Run then skips it), runs the same wait with exits (volunteer gone, magician cancelled,
    //   cap ShowtimeLeadsCore.kVolunteerWaitCap frames), then EA's Run, whose loop finds the queue empty. On an exit the
    //   volunteer's StageComplete exit reason is cleared, as EA does later, and Run returns false.
    //   Counters: [12764] volunteer gone, [12765] magician cancelled, [12766] cap reached, [16040] would-fix (switch off at
    //   run time): the volunteer is gone at entry or the magician is cancelled while the volunteer's queue is not empty,
    //   EA's wait kept (it throws or waits on); [16041] errors of the hook's own checks (EA's Run then runs as is).
    // stagefootprintfail (kStageFootprintFail): ShowStage+SetupStage.Run turns the stage's discouragement footprint off
    //   before its route to the setup spot; the route-fail return does not turn it back on (only PreShowSetup /
    //   PostShowCleanUp do), so Sims walk across an idle stage until the next show. Fix: after a failed
    //   RouteSimToStageSetupLocation(Sim) whose actor runs SetupStage, with no show in progress and no SimFest, EA's own
    //   SetPathingFootprint(true). Counters: [12768] restored, [12769] would restore (switch off), [12770] errors.
    // Check: tools/selftest/showtimeleads.
    public static partial class Fixes
    {
        static readonly FieldInfo sStlTrans = typeof(StageLightObject).GetField("mTransitioning", kInstAll);
        static readonly MethodInfo sStlSeq = typeof(StageLightObject).GetMethod("StartSequence", kInstAll, null, new Type[] { typeof(bool) }, null);
        static readonly FieldInfo sStlVolunteer = typeof(MagicianCareer.MagicianStageTricks).GetField("VolunteerSim", kInstAll);
        static readonly MethodInfo sStlFootprint = typeof(ShowStage).GetMethod("SetPathingFootprint", kInstAll);
        static readonly Dictionary<ulong, int> sStlOwners = new Dictionary<ulong, int>();

        static void ApplyShowtimeLeads()
        {
            Sims3.SimIFace.World.OnWorldQuitEventHandler += delegate { sStlOwners.Clear(); };  // a light sequence cut off by the quit never counts down
            if (Instantiator.kStageLightStuck && sStlTrans != null && sStlSeq != null)
                Patch(typeof(StageLightObject), "StartSequence", new Type[] { typeof(bool) }, typeof(StlLightHook), "SeqHook", "SeqOrig");
            if (Instantiator.kMagicVolunteerWait && sStlVolunteer != null)
                Patch(typeof(MagicianCareer.MagicianStageTricks), "Run", Type.EmptyTypes, typeof(StlTrickHook), "RunHook", "RunOrig");
            if (Instantiator.kStageFootprintFail && sStlFootprint != null)
                Patch(typeof(ShowStage), "RouteSimToStageSetupLocation", new Type[] { typeof(Sim) }, typeof(StlStageHook), "RouteHook", "RouteOrig");
        }

        static void StlOwner(ulong id, int d)
        {
            int n;
            sStlOwners.TryGetValue(id, out n);
            n += d;
            if (n <= 0) sStlOwners.Remove(id); else sStlOwners[id] = n;
        }

        public class StlLightHook
        {
            public void SeqHook(bool Yield)
            {
                object self = this;
                StageLightObject light = self as StageLightObject;
                if (light == null) { SeqOrig(Yield); return; }
                bool on = ShortcutOn("stagelightstuck");
                ulong id = light.ObjectId.Value;
                if (!on)
                {
                    // would-fix: the same stale test with the switch off; EA's sequence (and its endless wait) unchanged. The
                    // owner count is kept on this path too, so a sequence of this session is never counted as stale.
                    try
                    {
                        int n;
                        sStlOwners.TryGetValue(id, out n);
                        if (ShowtimeLeadsCore.LightFlagStale(true, (bool)sStlTrans.GetValue(light), n)) PatchCounters()[16336]++;
                    }
                    catch (Exception) { PatchCounters()[16337]++; }
                    StlOwner(id, 1);
                    try { SeqOrig(Yield); }
                    finally { StlOwner(id, -1); }
                    return;
                }
                int owners;
                sStlOwners.TryGetValue(id, out owners);
                try
                {
                    if (ShowtimeLeadsCore.LightFlagStale(on, (bool)sStlTrans.GetValue(light), owners))
                    {
                        sStlTrans.SetValue(light, false);
                        PatchCounters()[12760]++;
                    }
                }
                catch (Exception) { PatchCounters()[16337]++; }
                int waited = 0;
                while ((bool)sStlTrans.GetValue(light))
                {
                    if (ShowtimeLeadsCore.LightWaitOver(on, ++waited))
                    {
                        sStlTrans.SetValue(light, false);
                        PatchCounters()[12761]++;
                        break;
                    }
                    Simulator.Sleep(1u);
                }
                bool returned = false;
                StlOwner(id, 1);
                try
                {
                    SeqOrig(Yield);  // the flag is clear here, so EA's own wait does not loop
                    returned = true;
                }
                finally
                {
                    StlOwner(id, -1);
                    if (ShowtimeLeadsCore.LightClearAfter(on, returned, (bool)sStlTrans.GetValue(light)))
                    {
                        sStlTrans.SetValue(light, false);
                        PatchCounters()[12762]++;
                    }
                }
            }
            public void SeqOrig(bool Yield) { } // StageLightObject.StartSequence(bool)
        }

        public class StlTrickHook
        {
            public bool RunHook()
            {
                object self = this;
                MagicianCareer.MagicianStageTricks ii = self as MagicianCareer.MagicianStageTricks;
                if (ii == null) return RunOrig();
                if (!ShortcutOn("magicvolunteerwait"))
                {
                    try
                    {
                        // off: EA's own pick is not made here (its random pick stays EA's); a volunteer already set is judged
                        Sim w = sStlVolunteer.GetValue(ii) as Sim;
                        if (w != null && (w.HasBeenDestroyed || w.InteractionQueue == null
                            || (!w.InteractionQueue.IsInteractionQueueEmpty() && ii.Actor.HasExitReason(ExitReason.UserCanceled | ExitReason.CanceledByScript))))
                            PatchCounters()[16040]++;
                    }
                    catch (Exception) { PatchCounters()[16041]++; }
                    return RunOrig();
                }
                Sim v;
                try { v = sStlVolunteer.GetValue(ii) as Sim; }
                catch (Exception) { PatchCounters()[16041]++; return RunOrig(); }
                if (ii.Target is IShowController && v == null)
                {
                    // EA's own pick, as Run makes it; Run skips its pick when VolunteerSim is set
                    v = ii.Autonomous ? MagicianCareer.MagicianStageTricks.GetRandomVolunteer(ii.Actor, ii.Actor.LotCurrent) : ii.GetSelectedObject() as Sim;
                    sStlVolunteer.SetValue(ii, v);
                }
                if (v == null) return RunOrig();  // EA returns false
                v.AddExitReason(ExitReason.StageComplete);
                for (int frames = 0; ; frames++)
                {
                    bool gone = v.HasBeenDestroyed || v.InteractionQueue == null;
                    int step = ShowtimeLeadsCore.VolunteerStep(gone, !gone && v.InteractionQueue.IsInteractionQueueEmpty(),
                        ii.Actor.HasExitReason(ExitReason.UserCanceled | ExitReason.CanceledByScript), frames);
                    if (step == 0) break;
                    if (step != 4)
                    {
                        PatchCounters()[step == 1 ? 12764 : step == 2 ? 12765 : 12766]++;
                        if (!gone) v.ClearExitReasons();
                        return false;
                    }
                    Simulator.Sleep(0u);
                    if (!v.HasBeenDestroyed && v.InteractionQueue != null) v.InteractionQueue.CancelAllInteractions();
                }
                return RunOrig();
            }
            public bool RunOrig() { return false; } // MagicianCareer+MagicianStageTricks.Run
        }

        public class StlStageHook
        {
            public bool RouteHook(Sim actor)
            {
                bool routed = RouteOrig(actor);
                if (routed) return true;
                object self = this;
                try
                {
                    ShowStage stage = self as ShowStage;
                    if (stage == null || actor == null) return false;
                    bool on = ShortcutOn("stagefootprintfail");
                    int r = ShowtimeLeadsCore.FootprintAfterRoute(on, false, actor.CurrentInteraction is ShowStage.SetupStage, stage.ShowInProgress, stage.InSimFest);
                    if (r == 1) { sStlFootprint.Invoke(stage, new object[] { true }); PatchCounters()[12768]++; }
                    else if (r == 2) PatchCounters()[12769]++;
                }
                catch (Exception) { PatchCounters()[12770]++; }
                return false;
            }
            public bool RouteOrig(Sim actor) { return false; } // ShowStage.RouteSimToStageSetupLocation(Sim)
        }
    }
}
