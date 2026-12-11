using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // waitbound / waitboundhh (kWaitBound / kWaitBoundHh, default off; docs/889). The next sites of the flagwait family
    // (docs/939 §5), found by the stuck-loop sweep (tools/static/sib-shapes --stuck, rule WAITNOBOUND).
    // [verified, decompiled]
    //   1 JamController.RemoveJammer(Sim, true)  a jammer in SweetMoveRequested / PlayingSweetMove sleeps
    //       `while (state != Playing)`, then writes PendingExit and sleeps `while (state != Exited)`; neither loop reads an
    //       exit reason. Only UpdateStateForJammers writes those values, and PlayLoopCallBack runs it only for animation
    //       event 200 of mJammers[0]'s state machine. Both callers (JamWithInstrument.StopPlaying, the gig's
    //       ClearJamController) null the instrument's JamController right before the call, and JamWithInstrument.Cleanup
    //       removes the jammer only while that field still points at the controller: a Sim reset inside the wait stays
    //       listed for good. When it is mJammers[0] no event 200 comes any more and every later leaver of that jam hangs
    //       (npcstallend "cancel did not take": 377 Jam heads in the 12-11 trouble rank).
    //   2 JamController.AddJammer  a joiner sleeps `while (state == ReadyToPlay)` until the same update, an exit reason, or
    //       EA's own SetToPlaying for a lone jammer. Two joiners left alone (the first jammer removed with no update: reset,
    //       instrument reset) both wait; a household Sim stands there until the player cancels.
    //   3 Sim.ExtinguishSim.Run  after its timed loop `while (!beExtinguished.OutfitReady)`, written by a one-shot that the
    //       burning Sim's BeExtinguished starts; when that interaction ends first (reset, exit reason before BeingPutOut)
    //       the extinguisher, not cancellable by then, waits for good.
    // Fix: EA's bodies stay. Thin wrappers register the wait with one watcher task (every 30 ticks, only while a wait is
    // registered). It acts only when EA would wait on (WaitBoundCore + FlagWaitCore.Step): the writer gone for
    // kFlagWaitGraceMinutes, or the wait held for its cap (jam kWaitBoundJamMinutes; extinguish EA's kTimeToExtinguishSim
    // plus kWaitBoundExtinguishMarginMinutes). Then: 1 a dead first entry is dropped (EA's RemoveJammer(sim, false) writes:
    // Exited + list removal) so the next jammer's events run the update, else the leaver gets the update's write (Exited /
    // Playing); 2 a dead first entry is dropped, or the first waiting joiner gets EA's SetToPlaying (its lone-jammer exit);
    // 3 OutfitReady = true (the one-shot's write). EA's loop then ends and EA's code after it runs.
    // Root (shape "set before, cleared only on success"): a RemoveJammer(sim, true) that ends by an exception (the reset)
    // drops that Sim's entry, the removal EA's code would have made after the wait.
    // Scope (HhSharedCore.Scope on the waiting Sim): waitbound = Sims the player does not control, waitboundhh = household
    // and selected Sims (acts only with waitbound). Hooks are installed only when waitbound is on at load. A leaver out
    // of scope is still registered (never acted on) so that it is never taken for a dead entry.
    // Counters: [6867] leave waits ended, the update could not run / [6868] by the cap / [6869] join waits ended (EA's
    // SetToPlaying) / [6870] dead jam entries dropped / [6871] extinguish waits ended, owner gone / [6872] by the cap /
    // [6873] due but out of scope (once a wait) / [6874] errors / [6875] waits watched / [6876] watcher passes /
    // [6877] lines. Log "waitbound: ..." (capped at 100 lines a session, no names). Check: WaitBoundCheck.
    public static partial class Fixes
    {
        const int kWb = 6867;
        const int kWbLeave = 1, kWbJoin = 2, kWbExt = 3;
        sealed class WbEntry
        {
            public int Site; public bool Act, Counted; public JamController Ctl; public Sim Waiter; public InteractionInstance Inst;
            public Sim.BeExtinguished Be; public long Missing = -1, Held = -1; public int Stale;
        }
        static readonly List<WbEntry> sWbList = new List<WbEntry>();
        static FieldInfo sWbJammers, sWbExtTime;
        static MethodInfo sWbSetPlaying, sWbStopSound;
        static bool sWbPatched, sWbRunning;
        static long sWbBeat;
        static int sWbGen;

        static void ApplyWaitBound()
        {
            if (!ShortcutOn("waitbound")) { AppliedLog().Add("waitbound: off at load, not patched"); return; }
            sWbJammers = typeof(JamController).GetField("mJammers", kFwAll);
            sWbSetPlaying = typeof(JamController).GetMethod("SetToPlaying", kFwAll);
            sWbStopSound = typeof(JamController).GetMethod("StopSoundArray", kFwAll);
            sWbExtTime = typeof(Sim.ExtinguishSim).GetField("kTimeToExtinguishSim", kFwAll);
            bool states = (int)JamInfo.PlayState.Undefined == WaitBoundCore.kUndefined && (int)JamInfo.PlayState.ReadyToPlay == WaitBoundCore.kReadyToPlay
                && (int)JamInfo.PlayState.Playing == WaitBoundCore.kPlaying && (int)JamInfo.PlayState.Exited == WaitBoundCore.kExited
                && (int)JamInfo.PlayState.SweetMoveRequested == WaitBoundCore.kSweetRequested && (int)JamInfo.PlayState.PlayingSweetMove == WaitBoundCore.kSweetPlaying
                && (int)JamInfo.PlayState.PendingExit == WaitBoundCore.kPendingExit && (int)JamInfo.PlayState.Routing == WaitBoundCore.kRouting
                && (int)JamInfo.PlayState.WarmingUp == WaitBoundCore.kWarmingUp && (int)JamInfo.PlayState.RequstIdleState == WaitBoundCore.kRequestIdle;
            if (sWbJammers == null || sWbSetPlaying == null || sWbStopSound == null || sWbExtTime == null || !states)
            { AppliedLog().Add("waitbound: EA members not found, not patched"); return; }
            Patch(typeof(JamController), "RemoveJammer", new Type[] { typeof(Sim), typeof(bool) }, typeof(WbJamHook), "LeaveHook", "LeaveOrig");
            Patch(typeof(JamController), "AddJammer", new Type[] { typeof(Sim), typeof(BandInstrument), typeof(StateMachineClient) }, typeof(WbJamHook), "JoinHook", "JoinOrig");
            Patch(typeof(Sim.ExtinguishSim), "Run", Type.EmptyTypes, typeof(WbExtHook), "Hook", "Orig");
            sWbPatched = EpLive(typeof(WbJamHook), 2).Length == 0 && EpLive(typeof(WbExtHook), 1).Length == 0;
        }

        static bool WbLive(Sim s) { return s != null && !s.HasBeenDestroyed && s.InteractionQueue != null; }
        static void WbLog(string s) { int[] c = PatchCounters(); if (c[kWb + 10] < 100) { c[kWb + 10]++; DiagLine("waitbound: " + s); } }
        static long WbTicks(float minutes) { return SimClock.ConvertToTicks(minutes, TimeUnit.Minutes); }

        // every world load (from UfTpCleanupWorldLoad, sim thread): the old world's tasks died without their finally, so its
        // registrations and watcher flags are dropped here; the generation bump ends a watcher that did survive
        static void WaitListsWorldLoad()
        {
            sWbList.Clear(); sWbRunning = false; sWbGen++;
            sFwList.Clear(); sFwRunning = false; sFwGen++;
        }

        static bool WbScope(Sim s)
        {
            bool on = ShortcutOn("waitbound");
            return HhSharedCore.Scope(true, true, IsPlayerSim(s), on, on && ShortcutOn("waitboundhh")) == HhSharedCore.kGo;
        }

        static WbEntry WbAdd(int site, JamController ctl, Sim waiter, InteractionInstance inst)
        {
            if (!sWbPatched || waiter == null) return null;
            WbEntry e = new WbEntry();
            e.Site = site; e.Ctl = ctl; e.Waiter = waiter; e.Inst = inst;
            e.Act = WbScope(waiter);
            sWbList.Add(e);
            PatchCounters()[kWb + 8]++;
            long now = SimClock.CurrentTicks;
            if (!sWbRunning || WaitBoundCore.WatcherDead(now, sWbBeat, WaitBoundCore.kWatcherLimitTicks))
            {
                sWbRunning = true; sWbBeat = now; sWbGen++;
                Simulator.AddObject(new LoopTask(WbWatch));
            }
            return e;
        }
        static void WbRemove(WbEntry e) { if (e != null) sWbList.Remove(e); }

        // one task for every registered wait; ends when none is left (or a newer watcher took over)
        static void WbWatch()
        {
            int gen = sWbGen;
            try
            {
                while (sWbList.Count > 0 && gen == sWbGen)
                {
                    int[] c = PatchCounters();
                    c[kWb + 9]++;
                    long now = sWbBeat = SimClock.CurrentTicks;
                    long grace = WbTicks(Math.Max(0.1f, Instantiator.kFlagWaitGraceMinutes));
                    for (int i = sWbList.Count - 1; i >= 0; i--)
                    {
                        WbEntry e = sWbList[i];
                        try { if (!WbPass(e, now, grace)) sWbList.Remove(e); }
                        catch (Exception) { c[kWb + 7]++; sWbList.Remove(e); }
                    }
                    Simulator.Sleep(30u);
                }
            }
            finally { if (gen == sWbGen) sWbRunning = false; }
        }

        static bool WbRunsOn(Sim s, object target)
        {
            InteractionInstance cur = WbLive(s) ? s.CurrentInteraction : null;
            return cur != null && target != null && (object)cur.Target == target;
        }
        static bool WbLeaving(JamController ctl, Sim s)
        {
            for (int i = 0; i < sWbList.Count; i++) { WbEntry e = sWbList[i]; if (e.Site == kWbLeave && e.Ctl == ctl && e.Waiter == s) return true; }
            return false;
        }
        static bool WbGhost(JamController ctl, JamInfo j)
        {
            Sim s = j.Actor;
            BandInstrument ins = j.Instrument;
            return WaitBoundCore.Ghost(WbLive(s), WbLeaving(ctl, s), ins != null && ins.JamController == ctl, WbRunsOn(s, ins), (int)j.CurrentPlayState);
        }
        // EA's RemoveJammer(sim, false) for an entry: Exited, off the list, the jam sound stopped with the last one
        static void WbDrop(JamController ctl, List<JamInfo> l, JamInfo j)
        {
            j.CurrentPlayState = JamInfo.PlayState.Exited;
            l.Remove(j);
            if (l.Count == 0) sWbStopSound.Invoke(ctl, null);
            PatchCounters()[kWb + 3]++;
        }

        // false: drop the registration
        static bool WbPass(WbEntry e, long now, long grace)
        {
            int[] c = PatchCounters();
            Sim w = e.Waiter;
            if (e.Site == kWbExt)
            {
                // a wrapper whose finally never ran: drop it once the interaction is gone (as flagwait)
                if (!WbLive(w) || w.CurrentInteraction != e.Inst) return ++e.Stale < 2;
                e.Stale = 0;
                if (e.Be == null) e.Be = e.Inst.LinkedInteractionInstance as Sim.BeExtinguished;  // linked by Run when it queues the burning Sim's side
                Sim.BeExtinguished be = e.Be;
                bool heldX = WaitBoundCore.ExtinguishHeld(be != null, be != null && be.BeingPutOut, be != null && be.OutfitReady);
                Sim burning = be != null ? be.InstanceActor : null;
                bool runsX = heldX && WbLive(burning) && burning.CurrentInteraction == be;
                long capX = WbTicks(WaitBoundCore.ExtinguishCap((float)sWbExtTime.GetValue(null), Instantiator.kWaitBoundExtinguishMarginMinutes));
                int vx = FlagWaitCore.Step(heldX, true, runsX, now, grace, capX, ref e.Missing, ref e.Held);
                if (vx != FlagWaitCore.kOwnerGone && vx != FlagWaitCore.kCap) return true;
                if (!e.Act) { if (!e.Counted) { e.Counted = true; c[kWb + 6]++; } return true; }
                // The extinguisher paused OnFire / Torched before its loop and only BeExtinguished.Run's success path ends them
                // (FirefighterSituation.PutFireOnSimOut; nothing unpauses). With that side gone the release below would leave
                // the Sim burning for good on a paused buff and thanked for it: EA's own put-out first (review 12-11 r4 #1).
                if (vx == FlagWaitCore.kOwnerGone && burning != null && !burning.HasBeenDestroyed && burning.BuffManager != null
                    && Sims3.Gameplay.Services.FirefighterSituation.IsSimOnFire(burning))
                    Sims3.Gameplay.Services.FirefighterSituation.PutFireOnSimOut(burning);
                be.OutfitReady = true;
                c[vx == FlagWaitCore.kOwnerGone ? kWb + 4 : kWb + 5]++;
                WbLog("extinguish wait ended, " + (vx == FlagWaitCore.kOwnerGone ? "the burning Sim's side is gone" : "cap"));
                return true;
            }
            List<JamInfo> l = sWbJammers.GetValue(e.Ctl) as List<JamInfo>;
            JamInfo info = l != null ? e.Ctl.GetJammerInfo(w) : null;
            // a wrapper whose finally never ran (the Sim was reset inside the wait): the entry EA's code would have removed
            if (info == null || !WbRunsOn(w, info.Instrument))
            {
                if (++e.Stale < 2) return true;
                if (info != null && e.Site == kWbLeave && e.Act) { WbDrop(e.Ctl, l, info); WbLog("leaver reset inside the wait, entry dropped (watcher)"); }
                return false;
            }
            e.Stale = 0;
            int st = (int)info.CurrentPlayState;
            JamInfo first = l[0];
            bool selfFirst = first == info;
            bool firstGhost = !selfFirst && WbGhost(e.Ctl, first);
            bool held, runs;
            if (e.Site == kWbLeave) { held = WaitBoundCore.LeaveHeld(st); runs = selfFirst ? WaitBoundCore.PlayLoopState(st) : WaitBoundCore.Drives(firstGhost, (int)first.CurrentPlayState); }
            else { held = WaitBoundCore.JoinHeld(st, l.Count); runs = !selfFirst && WaitBoundCore.Drives(firstGhost, (int)first.CurrentPlayState); }
            long cap = WbTicks(WaitBoundCore.JamCap(Instantiator.kWaitBoundJamMinutes));
            int v = FlagWaitCore.Step(held, true, runs, now, grace, cap, ref e.Missing, ref e.Held);
            int act = e.Site == kWbLeave ? WaitBoundCore.LeaveAct(v, selfFirst, firstGhost) : WaitBoundCore.JoinAct(v, selfFirst, firstGhost);
            if (act == WaitBoundCore.kActNone) return true;
            if (!e.Act) { if (!e.Counted) { e.Counted = true; c[kWb + 6]++; } return true; }
            string why = v == FlagWaitCore.kOwnerGone ? "the jam update cannot run" : "cap";
            switch (act)
            {
                case WaitBoundCore.kActDropFirst:
                    // the entry dropped is another Sim's: a live one must be in scope itself (a household Sim's entry is
                    // not removed for an NPC's wait without waitboundhh); a dead Sim's entry has no gate
                    if (WbLive(first.Actor) && !WbScope(first.Actor)) { if (!e.Counted) { e.Counted = true; c[kWb + 6]++; } return true; }
                    WbDrop(e.Ctl, l, first);
                    WbLog("dead first jam entry dropped (" + (e.Site == kWbLeave ? "leave" : "join") + ", " + why + "), listed " + l.Count);
                    break;
                case WaitBoundCore.kActWrite:
                    info.CurrentPlayState = (JamInfo.PlayState)WaitBoundCore.LeaveWrite(st);
                    c[v == FlagWaitCore.kOwnerGone ? kWb : kWb + 1]++;
                    WbLog("leave wait ended in state " + st + ", " + why + ", listed " + l.Count);
                    break;
                case WaitBoundCore.kActSetPlaying:
                    sWbSetPlaying.Invoke(e.Ctl, new object[] { info.Instrument, info });
                    c[kWb + 2]++;
                    WbLog("join wait ended by EA's SetToPlaying, " + why + ", listed " + l.Count);
                    break;
            }
            return true;
        }

        // RemoveJammer(sim, true) left by an exception (the Sim's reset): EA's removal after the wait never ran
        static void WbLeaveAborted(WbEntry e)
        {
            try
            {
                if (!e.Act) return;
                List<JamInfo> l = sWbJammers.GetValue(e.Ctl) as List<JamInfo>;
                JamInfo info = l != null ? e.Ctl.GetJammerInfo(e.Waiter) : null;
                if (info == null) return;
                WbDrop(e.Ctl, l, info);
                WbLog("leaver reset inside the wait, entry dropped");
            }
            catch (Exception) { PatchCounters()[kWb + 7]++; }
        }

        public class WbJamHook
        {
            public void LeaveHook(Sim actor, bool playExitAnim)
            {
                WbEntry e = playExitAnim ? WbAdd(kWbLeave, (object)this as JamController, actor, null) : null;
                if (e == null) { LeaveOrig(actor, playExitAnim); return; }
                bool done = false;
                try { LeaveOrig(actor, playExitAnim); done = true; }
                finally { WbRemove(e); if (!done) WbLeaveAborted(e); }
            }
            public void LeaveOrig(Sim actor, bool playExitAnim) { } // receives JamController.RemoveJammer(Sim, bool)

            public JamInfo JoinHook(Sim s, BandInstrument instrument, StateMachineClient stateMachine)
            {
                WbEntry e = WbAdd(kWbJoin, (object)this as JamController, s, null);
                if (e == null) return JoinOrig(s, instrument, stateMachine);
                try { return JoinOrig(s, instrument, stateMachine); } finally { WbRemove(e); }
            }
            public JamInfo JoinOrig(Sim s, BandInstrument instrument, StateMachineClient stateMachine) { return null; } // receives JamController.AddJammer
        }

        public class WbExtHook
        {
            public bool Hook()
            {
                InteractionInstance ii = (object)this as InteractionInstance;
                WbEntry e = ii != null ? WbAdd(kWbExt, null, ii.InstanceActor, ii) : null;
                if (e == null) return Orig();
                try { return Orig(); } finally { WbRemove(e); }
            }
            public bool Orig() { return false; } // receives Sim+ExtinguishSim.Run's original body
        }

        public static string WaitBoundCheck(string what)
        {
            int[] c = PatchCounters();
            long m = -1, h = -1;
            bool rule = WaitBoundCore.LeaveWrite(WaitBoundCore.kPendingExit) == WaitBoundCore.kExited
                && WaitBoundCore.LeaveAct(FlagWaitCore.kOwnerGone, false, true) == WaitBoundCore.kActDropFirst
                && WaitBoundCore.JoinAct(FlagWaitCore.kOwnerGone, true, false) == WaitBoundCore.kActSetPlaying
                && !WaitBoundCore.Ghost(true, true, false, true, WaitBoundCore.kPendingExit)
                && FlagWaitCore.Step(true, true, false, 11, 10, 100, ref m, ref h) == FlagWaitCore.kWait;
            return "waitbound check: hooks live " + sWbPatched + ", rule " + (rule ? "ok" : "BROKEN") + ", waitbound " + (ShortcutOn("waitbound") ? "on" : "off")
                + ", waitboundhh " + (ShortcutOn("waitboundhh") ? "on" : "off") + ", watched now " + sWbList.Count + "; leave update gone " + c[kWb] + ", leave cap " + c[kWb + 1]
                + ", join set playing " + c[kWb + 2] + ", dead entries dropped " + c[kWb + 3] + ", extinguish owner gone " + c[kWb + 4] + ", extinguish cap " + c[kWb + 5]
                + ", out of scope " + c[kWb + 6] + ", errors " + c[kWb + 7] + ", watched " + c[kWb + 8] + ", passes " + c[kWb + 9] + ", lines " + c[kWb + 10];
        }
    }
}
