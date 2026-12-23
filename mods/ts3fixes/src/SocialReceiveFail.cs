using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // socialreceivefail (tuning kSocialReceiveFail, off by default; docs/546 §9).
    //
    // Lock [measured 2026-11-14, synctime step log]: the starter of a social (SocialInteractionA, sync Initiator) waits the
    // full 30 sim minutes (SocialInteraction.kSocialSyncGiveupTime) for its partner to reach SyncLevel.Routed, while the
    // partner's SocialInteractionB has already given up: its ReceiveSocialInteraction returned false 30+ minutes earlier.
    //
    // EA code [verified, decompiled]: after ReceiveSocialInteraction returns false, SocialInteractionB.Run adds RouteFailed to
    // its Sim, copies it to the starter (CopyExitReasonToLinkedInteraction: only if the starter's social is already running;
    // otherwise it cancels it, which did not stop it in these cases), then sits in WaitForMasterInteractionToFinish until the
    // starter's social stops running or the partner gets Finished. Until then the partner's SynchronizationLevel stays
    // Started (ReceiveSocialInteraction sets Started first; the only later writes are in its own success paths and in
    // WaitForSyncComplete after the master finished). Sim.IsAtSynchronizationLevelWith(partner, L) needs partner level >= L,
    // so for any L above Started the starter's wait cannot succeed; vanilla ends it only through the 30-minute giveup (or an
    // exit reason / failed social test), always via OnWaitForSynchronizationLevelWithSimFailed + false.
    //
    // Fix: in that state, end the wait at once through the same failure call. Same result, 30 sim minutes sooner; every Sim,
    // household included (EA bug fix). One case could differ [inferred, not seen]: if other code gave the partner a
    // Finished exit reason during those 30 minutes, it would leave WaitForMasterInteractionToFinish, reach Completed in
    // WaitForSyncComplete, and the vanilla wait would then succeed. Completed waits are left alone for that reason
    // (socialfinish adds Finished in exactly that wait).
    // Counters: [2312] waits ended early, [2313] errors.
    //
    // This file also owns the two hooks it shares with the synctime test log (SyncWaitLog.cs): a method can be patched
    // once, so the wait and receive hooks run the fix first and then call the test log's helpers when synctime is on.
    // The wait hook also runs socialunlinkend (SocialUnlinkEnd.cs, docs/650 §3), the receiver-side case.
    public static partial class Fixes
    {
        // ---- shared hooks (installed once, by whichever of socialreceivefail / the synctime test log comes first) ----

        static bool sSwCorePatched;

        static void ApplySocialReceiveFail() { PatchSyncWaitCore(); }

        static bool PatchSyncWaitCore()
        {
            if (sSwCorePatched) return true;
            bool ok = Patch(typeof(Sim), "WaitForSynchronizationLevelWithSim", new Type[] { typeof(Sim), typeof(Sim.SyncLevel), typeof(ExitReason), typeof(float), typeof(SyncLoopCallbackFunction), typeof(float), typeof(bool) }, typeof(SyncWaitHook), "WaitHook", "WaitOrig");
            ok &= Patch(typeof(SocialInteraction), "ReceiveSocialInteraction", new Type[0], typeof(ReceiveHook), "RecvHook", "RecvOrig");
            sSwCorePatched = ok;
            return ok;
        }

        public class SyncWaitHook
        {
            public bool WaitHook(Sim targetSim, Sim.SyncLevel desiredSynchLevel, ExitReason exitReasonInterrupt, float giveupTime, SyncLoopCallbackFunction loopCallback, float notifySimMinutes, bool performSocializeWithTest)
            {
                Sim me = (Sim)(object)this;
                // actdelay (ActDelay.cs, docs/684 §8), read-only: the time this Sim's task spends in the wait
                if (!ActSyncIn(me, ActDelayCore.kInSyncWait)) return WaitFixes(me, targetSim, desiredSynchLevel, exitReasonInterrupt, giveupTime, loopCallback, notifySimMinutes, performSocializeWithTest);
                try { return WaitFixes(me, targetSim, desiredSynchLevel, exitReasonInterrupt, giveupTime, loopCallback, notifySimMinutes, performSocializeWithTest); }
                finally { ActSync(me, false); }
            }
            bool WaitFixes(Sim me, Sim targetSim, Sim.SyncLevel desiredSynchLevel, ExitReason exitReasonInterrupt, float giveupTime, SyncLoopCallbackFunction loopCallback, float notifySimMinutes, bool performSocializeWithTest)
            {
                if (RfCannotSync(me, targetSim, desiredSynchLevel)) { SwLogEndedEarly(me, targetSim, desiredSynchLevel); return false; }
                if (SueCannotSync(me, targetSim, desiredSynchLevel)) return false;  // socialunlinkend (SocialUnlinkEnd.cs, docs/650 §3)
                if (NbpCannotStart(me, targetSim, desiredSynchLevel)) return false;  // npcbusypartner (NpcBusyPartner.cs, docs/577 §4)
                SyncLoopCallbackFunction ppw = PpwCallback(me, targetSim, desiredSynchLevel, loopCallback);  // petputdownwait (PetPutDownWait.cs, docs/578 §2)
                if (ppw != null) { loopCallback = ppw; notifySimMinutes = 1f; }
                long st = Fixes.SwBegin(me, targetSim, desiredSynchLevel);  // 0 unless synctime is on (test)
                if (st == 0) return WaitOrig(targetSim, desiredSynchLevel, exitReasonInterrupt, giveupTime, loopCallback, notifySimMinutes, performSocializeWithTest);
                bool r = false;
                try { r = WaitOrig(targetSim, desiredSynchLevel, exitReasonInterrupt, giveupTime, loopCallback, notifySimMinutes, performSocializeWithTest); return r; }
                finally { Fixes.SwFinish(me, targetSim, desiredSynchLevel, giveupTime, r, st); }
            }
            // frozen released v0.3.5 body and its two helpers, same text and names (hookbodies keeps a body by text): a Sim asleep in a sync wait of a v0.3.5 save lands in WaitFixes_v035 by IL checksum (SsRemap, docs/1021); live code never calls them (the live WaitFixes calls Fixes.SwBegin/SwFinish, which return a SaveHold token). The SwStat local is the saved object, never null at the finally.
            bool WaitFixes_v035(Sim me, Sim targetSim, Sim.SyncLevel desiredSynchLevel, ExitReason exitReasonInterrupt, float giveupTime, SyncLoopCallbackFunction loopCallback, float notifySimMinutes, bool performSocializeWithTest)
            {
                if (RfCannotSync(me, targetSim, desiredSynchLevel)) { SwLogEndedEarly(me, targetSim, desiredSynchLevel); return false; }
                if (SueCannotSync(me, targetSim, desiredSynchLevel)) return false;  // socialunlinkend (SocialUnlinkEnd.cs, docs/650 §3)
                if (NbpCannotStart(me, targetSim, desiredSynchLevel)) return false;  // npcbusypartner (NpcBusyPartner.cs, docs/577 §4)
                SyncLoopCallbackFunction ppw = PpwCallback(me, targetSim, desiredSynchLevel, loopCallback);  // petputdownwait (PetPutDownWait.cs, docs/578 §2)
                if (ppw != null) { loopCallback = ppw; notifySimMinutes = 1f; }
                SwStat st = SwBegin(me, targetSim, desiredSynchLevel);  // null unless synctime is on (test)
                if (st == null) return WaitOrig(targetSim, desiredSynchLevel, exitReasonInterrupt, giveupTime, loopCallback, notifySimMinutes, performSocializeWithTest);
                bool r = false;
                try { r = WaitOrig(targetSim, desiredSynchLevel, exitReasonInterrupt, giveupTime, loopCallback, notifySimMinutes, performSocializeWithTest); return r; }
                finally { SwFinish(me, targetSim, desiredSynchLevel, giveupTime, r, st); }
            }
            static SwStat SwBegin(Sim me, Sim target, Sim.SyncLevel level)
            {
                if (!ShortcutOn("synctime")) return null;
                try
                {
                    int calls = ++sSwCalls;
                    if (calls % 500 == 0) HcLine("syncwait heartbeat: " + calls + " waits, " + sSwLines + " logged, " + sSwSims.Count + " in progress, " + sSwErrors + " errors");
                    for (int i = sSwStats.Count - 1; i >= 0; i--) if (calls - sSwStats[i].Call > 2000) { sSwSims.RemoveAt(i); sSwStats.RemoveAt(i); }
                    if (SwFind(me) >= 0) return null;
                    SwStat st = new SwStat();
                    st.Call = calls; st.Level = level; st.Target = target; st.T0 = SimClock.CurrentTicks;
                    st.In = me.CurrentInteraction != null ? me.CurrentInteraction.GetType().Name : "none";
                    sSwSims.Add(me); sSwStats.Add(st);
                    return st;
                }
                catch (Exception) { sSwErrors++; return null; }
            }
            static void SwFinish(Sim me, Sim target, Sim.SyncLevel level, float giveupTime, bool r, SwStat st)
            {
                try
                {
                    int at = SwFind(me);
                    if (at >= 0) { sSwSims.RemoveAt(at); sSwStats.RemoveAt(at); }
                    float min = SimClock.ConvertFromTicks(SimClock.CurrentTicks - st.T0, TimeUnit.Minutes);
                    if (!r && min >= giveupTime) SwCountTimeout(me, target, level, min);
                    if ((min < 1f && r) || sSwLines >= 3000) return;
                    sSwLines++;
                    string res = r ? "ok" : (min >= giveupTime ? "timeout" : (me.HasExitReason(ExitReason.SynchronizationFailed) ? "failed" : "exit"));
                    HcLine("syncwait: " + SwWho(me) + " -> " + SwWho(target) + ", " + level + ", " + res + ", " + min.ToString("0.0") + "/" + giveupTime.ToString("0") + " min, checks " + st.Checks + " " + (st.CheckUs / 1000) + " ms, in "
                        + SwIn(me) + ", partner in " + SwPartner(me, target) + (r ? "" : SwSyncState(me, target) + SwExits(me, target)) + ", " + HcSimTime());
                }
                catch (Exception) { sSwErrors++; }
            }
            public bool WaitOrig(Sim targetSim, Sim.SyncLevel desiredSynchLevel, ExitReason exitReasonInterrupt, float giveupTime, SyncLoopCallbackFunction loopCallback, float notifySimMinutes, bool performSocializeWithTest) { return false; } // receives the original
        }

        public class ReceiveHook
        {
            public bool RecvHook()
            {
                // actdelay (ActDelay.cs, docs/684 §8), read-only: the receiver's wait for the starter's first route
                Sim adSim = ((SocialInteraction)(object)this).InstanceActor;
                if (!ActSyncIn(adSim, ActDelayCore.kInReceive)) return RecvFixes();
                try { return RecvFixes(); }
                finally { ActSync(adSim, false); }
            }
            bool RecvFixes()
            {
                SwStep(this, "receive>");
                bool r = false;
                try { r = RecvOrig(); return r; }
                finally { SwStep(this, r ? "receive<ok" : "receive<fail"); RfReceiveDone(this, r); }
            }
            public bool RecvOrig() { return false; } // receives the original
        }

        // ---- the fix ----

        // SocialInteractionB instances whose ReceiveSocialInteraction returned false and that may still be running;
        // compared by reference, stale ones dropped whenever the list is touched.
        static readonly List<SocialInteraction> sRfFailed = new List<SocialInteraction>();

        static void RfPrune()
        {
            for (int i = sRfFailed.Count - 1; i >= 0; i--)
            {
                SocialInteraction x = sRfFailed[i];
                Sim xa = x.InstanceActor;
                if (xa == null || xa.CurrentInteraction != x) sRfFailed.RemoveAt(i);
            }
        }

        // Receiver side: remember a SocialInteractionB whose ReceiveSocialInteraction just returned false.
        static void RfReceiveDone(object ii, bool r)
        {
            try
            {
                if (r || !ShortcutOn("socialreceivefail")) return;
                SocialInteractionB b = ii as SocialInteractionB;
                if (b == null) return;
                RfPrune();
                if (sRfFailed.Count < 256) sRfFailed.Add(b);
            }
            catch (Exception) { PatchCounters()[2313]++; }
        }

        // Why a starter's wait is or is not the parked-receiver case (shared by the fix and the synctime test counters).
        enum RfCase { Parked, NoList, NotInitiator, NotLinked, NotFailed, PartnerMoved }

        static RfCase RfClassify(Sim me, Sim target, Sim.SyncLevel level)
        {
            if (sRfFailed.Count == 0 || target == null || level <= Sim.SyncLevel.Started || level == Sim.SyncLevel.Completed) return RfCase.NoList;
            if (me.SynchronizationRole != Sim.SyncRole.Initiator) return RfCase.NotInitiator;
            InteractionInstance a = me.CurrentInteraction;
            SocialInteractionB b = a != null ? a.LinkedInteractionInstance as SocialInteractionB : null;
            if (b == null || b.InstanceActor != target || target.CurrentInteraction != b) return RfCase.NotLinked;
            bool failed = false;
            for (int i = 0; i < sRfFailed.Count && !failed; i++) failed = object.ReferenceEquals(sRfFailed[i], b);
            if (!failed) return RfCase.NotFailed;
            // still parked after its failure: at Started, aimed at me, and not released by a Finished exit reason
            if (target.SynchronizationLevel != Sim.SyncLevel.Started || target.SynchronizationTarget != me || target.HasExitReason(ExitReason.Finished)) return RfCase.PartnerMoved;
            return RfCase.Parked;
        }

        // Starter side: true when the wait provably cannot succeed (see the header), after the vanilla failure call.
        static bool RfCannotSync(Sim me, Sim target, Sim.SyncLevel level)
        {
            try
            {
                if (sRfFailed.Count == 0 || !ShortcutOn("socialreceivefail") || RfClassify(me, target, level) != RfCase.Parked) return false;
                me.SynchronizationSleeping = me.SynchronizationLevel >= level;  // as the vanilla wait sets it on entry
                me.OnWaitForSynchronizationLevelWithSimFailed(target);
                PatchCounters()[2312]++;
                return true;
            }
            catch (Exception) { PatchCounters()[2313]++; return false; }
        }
    }
}
