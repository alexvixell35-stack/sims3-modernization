using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // kidstvtimer (tuning kKidsTvTimer, ON by default, EA bug fix; docs/5500). A pregnant Sim's kids-TV timer is closed
    // on every exit from a watch, and a timer left open by an earlier exit never pays out its gap.
    //
    // [verified, decompiled TV.WatchTV / Pregnancy] Pregnancy.StartWatchingKidsTv opens the timer (mTvStartTime, a saved
    // field; ignored while it is already open) and StopWatchingKidsTv adds kKidMultiplierPerHour per elapsed hour (more
    // when the kids-radio timer is open too) to mMultipleBabiesMultiplier, which birth clamps to kMaxBabyMultiplier and
    // multiplies into kChanceOfTwins / kChanceOfTriplets. WatchTV.Run starts the timer before the home-movie in-use early
    // return (StandardExit; return false) and stops it only at the end of Run, and only when the TV still shows a kids
    // channel. WatchTV.Cleanup never stops it. So a home movie already in use, a reset or an exception mid-watch, or a
    // channel change in the gap before the Sim joins the TV's watcher list (OnChannelChangeNotifyPregnantSims walks that
    // list only) leaves the timer open. Nothing closes it until a later stop, which then pays the whole gap: 14.5 h or more
    // reaches the cap, a 75% twin chance instead of 2.5%.
    // Fix, all through EA's own Pregnancy methods and field:
    //   1. Cleanup (every exit path, also a queue cancel): when the Sim's timer is still open and no other watch of the Sim
    //      runs, it is closed. If this watch opened it (the start was seen in this watch), EA's StopWatchingKidsTv pays the
    //      time since that start: the same as EA's own end-of-Run stop, bounded by this watch. Otherwise (a timer from
    //      before the load, or opened outside any watch) it is closed with no pay-out.
    //   2. StartWatchingKidsTv on a timer that is already open: no EA path starts an open timer except after such a leak,
    //      so the stale start is dropped first and the timer restarts now (no pay-out for the gap).
    // The odds never go above what EA's normal accrual gives for the time actually watched. No EA tuning value changes.
    // Applies to all Sims (a bug fix, not a teleport, a fake or a save-format change; docs/1024).
    //
    // Counters: [46600] would (an open timer found at a Cleanup or a start, switch off), [46601] closed with EA's pay-out
    // (this watch), [46602] stale timer closed at Cleanup with no pay-out, [46603] errors, [46604] stale start dropped at a
    // new start. Check: KidsTvTimerChecks.cs.
    public static partial class Fixes
    {
        const int kKtWould = 46600, kKtClosed = 46601, kKtDropped = 46602, kKtErrors = 46603, kKtStartDropped = 46604;
        static readonly FieldInfo sKtStart = typeof(Pregnancy).GetField("mTvStartTime", kInstAll);
        // Pregnancy -> the WatchTV that was running for the mother when her timer was last started (not saved: after a load
        // an open timer has no owner and closes with no pay-out).
        static readonly Dictionary<Pregnancy, InteractionInstance> sKtOwner = new Dictionary<Pregnancy, InteractionInstance>();

        static void ApplyKidsTvTimer()
        {
            if (!ShortcutOn("kidstvtimer")) return;
            string miss = SpNames("Pregnancy.mTvStartTime", sKtStart);
            if (miss.Length > 0) { AppliedLog().Add("kidstvtimer: not found: " + miss); return; }
            Patch(typeof(Pregnancy), "StartWatchingKidsTv", Type.EmptyTypes, typeof(KtPregHook), "StartHook", "StartOrig");
            Patch(typeof(TV.WatchTV), "Cleanup", Type.EmptyTypes, typeof(KtWatchHook), "CleanupHook", "CleanupOrig");
        }

        // Pure (also used by the check): what a Cleanup does with the Sim's timer.
        //   0 = nothing (closed, or another watch of the Sim runs), 1 = EA's stop (pay-out), 2 = close with no pay-out.
        internal static int KtCleanupAction(bool open, bool otherWatchRuns, bool startedInThisWatch)
        {
            if (!open || otherWatchRuns) return 0;
            return startedInThisWatch ? 1 : 2;
        }

        internal static long KtTicks(Pregnancy p) { return ((DateAndTime)sKtStart.GetValue(p)).Ticks; }

        internal static void KtClear(Pregnancy p)
        {
            DateAndTime t = (DateAndTime)sKtStart.GetValue(p);
            t.Ticks = 0L;
            sKtStart.SetValue(p, t);
        }

        public class KtPregHook
        {
            public void StartHook()
            {
                Pregnancy p = (Pregnancy)(object)this;
                int[] c = PatchCounters();
                try
                {
                    if (KtTicks(p) > 0L)
                    {
                        if (ShortcutOn("kidstvtimer")) { KtClear(p); c[kKtStartDropped]++; }
                        else c[kKtWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kKtErrors]++; }
                StartOrig();
                try
                {
                    Sim mom = p.Mom;
                    InteractionInstance cur = mom != null ? mom.CurrentInteraction : null;
                    if (cur is TV.WatchTV) sKtOwner[p] = cur; else sKtOwner.Remove(p);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kKtErrors]++; }
            }
            public void StartOrig() { }
        }

        public class KtWatchHook
        {
            public void CleanupHook()
            {
                CleanupOrig();
                int[] c = PatchCounters();
                try
                {
                    TV.WatchTV w = (TV.WatchTV)(object)this;
                    Sim a = w.Actor;
                    if (a == null || a.SimDescription == null || !a.SimDescription.IsPregnant) return;
                    Pregnancy p = a.SimDescription.Pregnancy;
                    if (p == null) return;
                    InteractionInstance cur = a.CurrentInteraction;
                    InteractionInstance owner;
                    sKtOwner.TryGetValue(p, out owner);
                    int act = KtCleanupAction(KtTicks(p) != 0L, cur != null && cur != w && cur is TV.WatchTV, owner == w);
                    if (act == 0) return;
                    if (!ShortcutOn("kidstvtimer")) { c[kKtWould]++; return; }
                    if (act == 1) { p.StopWatchingKidsTv(); c[kKtClosed]++; }
                    else { KtClear(p); c[kKtDropped]++; }
                    sKtOwner.Remove(p);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kKtErrors]++; }
            }
            public void CleanupOrig() { }
        }
    }
}
