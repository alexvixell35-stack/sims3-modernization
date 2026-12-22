using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // svcleavealarm (tuning kSvcLeaveAlarm, default off; docs/12100). EA bug fix: a service situation's work alarm keeps
    // firing after the worker's leave is decided [verified, decompiled + ilspycmd].
    //   MaidSituation.mTimeToFinishHandle: armed in OnStartCleaning (2 h, 2-6 h for an inappropriate maid), removed only in
    //     the situation's CleanUp. Dismissed (SetToLeave -> LeaveLot) or fired (SetToFire -> NPCIsFired) before it fires, the
    //     maid still runs TimeToFinish: Lot.MagicallyCleanUp() cleans the whole lot, and SetState(LeaveLot) replaces the
    //     current state. In NPCIsFired that drops the state's OnFinished, so Service.FireSim never runs and the fired maid
    //     stays in the pool (she is sent again); in LeaveLot it restarts the leave (a second drive-away, callbacks of the
    //     first one cleared).
    //   BabysitterSituationBase.mCheckForChildAlarm: a 10-minute repeating alarm armed in Babysitting.Init, removed only in
    //     EndService (dismiss, fire and job done exit without it). During LeaveLot / NPCIsFired CheckForChild still runs:
    //     with no child left it calls SetToLeave again (a new LeaveLot every 10 minutes), a lonely child gets the leaving
    //     babysitter's AddExitReason(Finished) plus a pushed Chat, a hungry one a cooking push. After the situation has
    //     exited (a worker that outlives it) it acts on a dead situation.
    // Fix: in those two callbacks, a worker whose situation is in LeaveLot or NPCIsFired does nothing (EA already decided the
    // leave); a babysitter alarm whose situation has exited is removed the way EA's EndService removes it. Every other state:
    // EA's callback unchanged. Every lot (EA bug fix; nothing teleported, faked or saved differently).
    // Counters [10650] maid finish alarms skipped while leaving / fired, [10651] babysitter checks skipped while leaving /
    // fired, [10652] babysitter alarms removed after the situation ended, [10653] errors (EA's callback ran), [16151] / [16152]
    // would-fix with the switch off (maid finish alarm / babysitter check the fix would skip or remove).
    public static partial class Fixes
    {
        static void ApplySvcLeaveAlarm()
        {
            Patch(typeof(MaidSituation), "TimeToFinish", Type.EmptyTypes, typeof(SlaMaidHook), "FinishHook", "FinishOrig");
            Patch(typeof(BabysitterSituationBase.Babysitting), "CheckForChild", Type.EmptyTypes, typeof(SlaSitterHook), "CheckHook", "CheckOrig");
        }

        static string SlaStateName(Situation root)
        {
            Situation child = root != null ? root.Child : null;
            return child != null ? child.GetType().Name : "";
        }

        // true: handled here (EA's TimeToFinish does not run). on = svcleavealarm; off: the same read-only decision counts
        // would-fix [16151] and EA's callback runs.
        static bool SlaMaid(MaidSituation maid, bool on)
        {
            try
            {
                if (maid == null) return false;
                int v = SvcLeaveAlarmCore.Decide(true, SlaStateName(maid), false);
                if (v != SvcLeaveAlarmCore.kSkip) return false;
                if (!on) { PatchCounters()[16151]++; return false; }
                PatchCounters()[10650]++;
                return true;
            }
            catch (Exception) { PatchCounters()[10653]++; return false; }
        }

        // true: handled here (EA's CheckForChild does not run). on = svcleavealarm; off: the same read-only decision counts
        // would-fix [16152] (skip or drop) and EA's callback runs.
        static bool SlaSitter(BabysitterSituationBase.Babysitting step, bool on)
        {
            try
            {
                BabysitterSituationBase sit = step != null ? step.Parent : null;
                if (sit == null) return false;
                int v = SvcLeaveAlarmCore.Decide(true, SlaStateName(sit), sit.SituationExited);
                if (!on) { if (v != SvcLeaveAlarmCore.kEa) PatchCounters()[16152]++; return false; }
                if (v == SvcLeaveAlarmCore.kSkip) { PatchCounters()[10651]++; return true; }
                if (v != SvcLeaveAlarmCore.kDrop) return false;
                Sim w = sit.Worker;
                if (w != null && !w.HasBeenDestroyed) w.RemoveAlarm(sit.mCheckForChildAlarm);  // EA's EndService call
                sit.mCheckForChildAlarm = AlarmHandle.kInvalidHandle;
                PatchCounters()[10652]++;
                return true;
            }
            catch (Exception) { PatchCounters()[10653]++; return false; }
        }

        // Agent check (repro svcleavealarm-check): hooks in place, switch and counters. The live cases need a maid dismissed
        // or fired before her finish alarm, or a babysitter leaving with a lonely / hungry child or no child left (docs/12100 §4).
        public static string SvcLeaveAlarmCheck(string what)
        {
            int[] c = PatchCounters();
            return "svcleavealarm " + what + ": hooks=" + (EpSwapCount(typeof(SlaMaidHook)) + EpSwapCount(typeof(SlaSitterHook))) + "/2 switch=" + (ShortcutOn("svcleavealarm") ? 1 : 0)
                + " maidskipped=" + c[10650] + " sitterskipped=" + c[10651] + " sitterremoved=" + c[10652] + " maidwould=" + c[16151] + " sitterwould=" + c[16152] + " errors=" + c[10653];
        }

        // Swapped onto MaidSituation.TimeToFinish: `this` is EA's situation.
        public class SlaMaidHook
        {
            public void FinishHook() { if (SlaMaid((MaidSituation)(object)this, ShortcutOn("svcleavealarm"))) return; FinishOrig(); }
            public void FinishOrig() { } // receives MaidSituation.TimeToFinish
        }

        // Swapped onto BabysitterSituationBase+Babysitting.CheckForChild: `this` is EA's (already replaced) Babysitting step.
        public class SlaSitterHook
        {
            public void CheckHook() { if (SlaSitter((BabysitterSituationBase.Babysitting)(object)this, ShortcutOn("svcleavealarm"))) return; CheckOrig(); }
            public void CheckOrig() { } // receives BabysitterSituationBase+Babysitting.CheckForChild
        }
    }
}
