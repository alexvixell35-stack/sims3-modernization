using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline self-check of the docs/889 rules (WaitBoundCore with FlagWaitCore.Step as WaitBound.cs calls them): a small model
// of EA's jam controller (list of entries, the update that runs only for the first entry's play loop) run with and
// without the watcher. EA alone must hang in the stuck states and never be touched in the live ones.
static class WaitBoundTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    sealed class J { public bool Live = true, Leaving, PointsHere = true, RunsOn = true, Joining; public int St; public long Missing = -1, Held = -1; }
    const int W = WaitBoundCore.kActWrite, D = WaitBoundCore.kActDropFirst, P = WaitBoundCore.kActSetPlaying;

    static bool Ghost(J j) { return WaitBoundCore.Ghost(j.Live, j.Leaving, j.PointsHere, j.RunsOn, j.St); }

    // EA's UpdateStateForJammers, run from event 200 of the first entry's machine (so only when that machine loops Play)
    static void EaUpdate(List<J> l)
    {
        if (l.Count == 0 || !l[0].Live || !l[0].RunsOn || !WaitBoundCore.PlayLoopState(l[0].St)) return;
        foreach (J j in l)
        {
            if (j.St == WaitBoundCore.kPendingExit) j.St = WaitBoundCore.kExited;
            else if (j.St == WaitBoundCore.kReadyToPlay || j.St == WaitBoundCore.kSweetPlaying) j.St = WaitBoundCore.kPlaying;
            else if (j.St == WaitBoundCore.kSweetRequested) j.St = WaitBoundCore.kSweetPlaying;
        }
    }
    // EA's RemoveJammer(sim, true) / AddJammer loops for the waiting entries: one tick
    static void EaLoops(List<J> l)
    {
        for (int i = l.Count - 1; i >= 0; i--)
        {
            J j = l[i];
            if (j.Leaving && j.St == WaitBoundCore.kPlaying) j.St = WaitBoundCore.kPendingExit;
            else if (j.Leaving && j.St == WaitBoundCore.kExited) l.RemoveAt(i);
            else if (j.Joining && j.St == WaitBoundCore.kReadyToPlay && l.Count <= 1) j.St = WaitBoundCore.kPlaying;
            if (j.Joining && j.St != WaitBoundCore.kReadyToPlay) j.Joining = false;
        }
    }
    // WaitBound.cs WbPass for one registered waiter; returns the action taken
    static int Watch(List<J> l, J w, long now, long grace, long cap)
    {
        if (!l.Contains(w)) return 0;
        J first = l[0];
        bool selfFirst = first == w, firstGhost = !selfFirst && Ghost(first), held, runs;
        if (w.Leaving) { held = WaitBoundCore.LeaveHeld(w.St); runs = selfFirst ? WaitBoundCore.PlayLoopState(w.St) : WaitBoundCore.Drives(firstGhost, first.St); }
        else { held = WaitBoundCore.JoinHeld(w.St, l.Count); runs = !selfFirst && WaitBoundCore.Drives(firstGhost, first.St); }
        int v = FlagWaitCore.Step(held, true, runs, now, grace, cap, ref w.Missing, ref w.Held);
        int act = w.Leaving ? WaitBoundCore.LeaveAct(v, selfFirst, firstGhost) : WaitBoundCore.JoinAct(v, selfFirst, firstGhost);
        if (act == D) { first.St = WaitBoundCore.kExited; l.Remove(first); }
        else if (act == W) w.St = WaitBoundCore.LeaveWrite(w.St);
        else if (act == P) w.St = WaitBoundCore.kPlaying;
        return act;
    }
    // ticks until every waiter is through (-1: never within the limit); watcher every 30 ticks when on
    static long Run(List<J> l, J[] waiters, bool watcher, bool eaEvents, out int acts, long grace = 60, long cap = 1200, long limit = 5000)
    {
        acts = 0;
        for (long t = 0; t < limit; t++)
        {
            if (eaEvents && t % 8 == 7) EaUpdate(l);
            EaLoops(l);
            bool waiting = false;
            foreach (J w in waiters) if ((w.Leaving && l.Contains(w)) || w.Joining) waiting = true;
            if (!waiting) return t;
            if (watcher && t % 30 == 0) foreach (J w in waiters) if (Watch(l, w, t, grace, cap) != 0) acts++;
        }
        return -1;
    }
    static J Mk(int st, bool leaving = false, bool joining = false) { J j = new J(); j.St = st; j.Leaving = leaving; j.Joining = joining; if (leaving) j.PointsHere = false; return j; }

    static void Main()
    {
        int acts;
        // ---- live jam: EA's update ends every wait, the watcher never acts
        foreach (int st in new[] { WaitBoundCore.kPlaying, WaitBoundCore.kSweetRequested, WaitBoundCore.kSweetPlaying })
        {
            J a = Mk(WaitBoundCore.kPlaying), b = Mk(st, true);
            List<J> l = new List<J> { a, b };
            long t = Run(l, new[] { b }, true, true, out acts);
            Check(t >= 0 && t < 60 && acts == 0 && l.Count == 1, "live jam, leaver from state " + st + ": EA ends it, watcher silent");
        }
        {
            J a = Mk(WaitBoundCore.kPlaying, true);
            List<J> l = new List<J> { a, Mk(WaitBoundCore.kPlaying) };
            long t = Run(l, new[] { a }, true, true, out acts);
            Check(t >= 0 && acts == 0, "the first jammer leaves: its own play loop still sends the event, watcher silent");
        }
        {
            J a = Mk(WaitBoundCore.kPlaying), b = Mk(WaitBoundCore.kReadyToPlay, false, true);
            List<J> l = new List<J> { a, b };
            long t = Run(l, new[] { b }, true, true, out acts);
            Check(t >= 0 && acts == 0 && b.St == WaitBoundCore.kPlaying, "joiner behind a playing jammer: EA's update, watcher silent");
        }
        // ---- dead first entry (a Sim reset inside RemoveJammer's wait: listed, instrument let go, runs something else)
        foreach (int dead in new[] { WaitBoundCore.kPendingExit, WaitBoundCore.kPlaying, WaitBoundCore.kSweetPlaying, WaitBoundCore.kExited, WaitBoundCore.kReadyToPlay })
        {
            J g = Mk(dead); g.PointsHere = false; g.RunsOn = false;
            J b = Mk(WaitBoundCore.kPlaying, true), c = Mk(WaitBoundCore.kPlaying);
            List<J> l = new List<J> { g, b, c };
            Check(Run(l, new[] { b }, false, true, out acts) == -1, "dead first entry (state " + dead + "): EA alone hangs the leaver for good");
            g = Mk(dead); g.PointsHere = false; g.RunsOn = false; b = Mk(WaitBoundCore.kPlaying, true); c = Mk(WaitBoundCore.kPlaying);
            l = new List<J> { g, b, c };
            long t = Run(l, new[] { b }, true, true, out acts);
            Check(t >= 0 && t < 200 && !l.Contains(g) && !l.Contains(b) && l.Count == 1 && c.St == WaitBoundCore.kPlaying, "dead first entry (state " + dead + "): dropped after the grace, EA's update ends the leave, the others play on");
        }
        {
            J g = Mk(WaitBoundCore.kPlaying); g.Live = false;
            J b = Mk(WaitBoundCore.kSweetPlaying, true);
            List<J> l = new List<J> { g, b };
            long t = Run(l, new[] { b }, true, true, out acts);
            Check(t >= 0 && l.Count == 0, "first entry's Sim destroyed, leaver in a sweet move: ghost dropped, leaver through both waits");
        }
        // within the grace nothing happens
        {
            J g = Mk(WaitBoundCore.kPlaying); g.RunsOn = false;
            J b = Mk(WaitBoundCore.kPendingExit, true);
            List<J> l = new List<J> { g, b };
            Check(Watch(l, b, 0, 60, 1200) == 0 && Watch(l, b, 30, 60, 1200) == 0 && l.Count == 2, "dead first entry: nothing inside the grace");
            Check(Watch(l, b, 60, 60, 1200) == D && l.Count == 1 && l[0] == b, "grace over: the dead entry goes, not the leaver's state");
        }
        // ---- the update stopped though the first entry looks alive: only the cap acts, with the update's own write
        {
            J a = Mk(WaitBoundCore.kPlaying), b = Mk(WaitBoundCore.kPlaying, true);
            List<J> l = new List<J> { a, b };
            Check(Run(l, new[] { b }, false, false, out acts) == -1, "no event 200: EA alone hangs");
            a = Mk(WaitBoundCore.kPlaying); b = Mk(WaitBoundCore.kSweetRequested, true); l = new List<J> { a, b };
            long t = Run(l, new[] { b }, true, false, out acts);
            Check(t >= 1200 && t < 1300 && l.Count == 1 && l[0] == a && a.St == WaitBoundCore.kPlaying, "no event 200, live first: untouched until the cap, then Playing and Exited written, the first jammer kept");
        }
        // ---- joiners alone
        {
            J b = Mk(WaitBoundCore.kReadyToPlay, false, true), c = Mk(WaitBoundCore.kReadyToPlay, false, true);
            List<J> l = new List<J> { b, c };
            Check(Run(l, new[] { b, c }, false, true, out acts) == -1, "two joiners alone: EA waits on (nobody's play loop runs)");
            b = Mk(WaitBoundCore.kReadyToPlay, false, true); c = Mk(WaitBoundCore.kReadyToPlay, false, true); l = new List<J> { b, c };
            long t = Run(l, new[] { b, c }, true, true, out acts);
            Check(t >= 0 && t < 200 && acts == 1 && b.St == WaitBoundCore.kPlaying && c.St == WaitBoundCore.kPlaying, "two joiners alone: the first gets EA's SetToPlaying, the second EA's update");
        }
        {
            J g = Mk(WaitBoundCore.kPlaying); g.RunsOn = false;
            J b = Mk(WaitBoundCore.kReadyToPlay, false, true);
            List<J> l = new List<J> { g, b };
            long t = Run(l, new[] { b }, true, true, out acts);
            Check(t >= 0 && l.Count == 1 && b.St == WaitBoundCore.kPlaying, "joiner behind a dead entry: entry dropped, EA's lone-jammer exit plays it");
        }
        Check(WaitBoundCore.JoinAct(FlagWaitCore.kOwnerGone, false, false) == WaitBoundCore.kActNone, "joiner behind another live waiting entry: waits for that one");
        Check(WaitBoundCore.JoinAct(FlagWaitCore.kCap, false, false) == P, "joiner behind a live entry at the cap: plays");
        Check(WaitBoundCore.JoinAct(FlagWaitCore.kWait, true, false) == 0 && WaitBoundCore.LeaveAct(FlagWaitCore.kWait, false, true) == 0 && WaitBoundCore.LeaveAct(FlagWaitCore.kDone, false, true) == 0, "no verdict, no action");
        Check(!WaitBoundCore.JoinHeld(WaitBoundCore.kReadyToPlay, 1) && !WaitBoundCore.JoinHeld(WaitBoundCore.kPlaying, 3) && WaitBoundCore.JoinHeld(WaitBoundCore.kReadyToPlay, 2), "join held: ReadyToPlay with two or more listed");
        // ---- ghost rule
        Check(!WaitBoundCore.Ghost(true, true, false, false, WaitBoundCore.kPendingExit), "a registered leaver is never a ghost");
        Check(!WaitBoundCore.Ghost(true, false, false, true, WaitBoundCore.kPendingExit) && !WaitBoundCore.Ghost(true, false, false, true, WaitBoundCore.kSweetPlaying),
            "a leaver resumed from a save (not registered, instrument let go, still in its jam) is kept");
        foreach (int st in new[] { WaitBoundCore.kRouting, WaitBoundCore.kWarmingUp, WaitBoundCore.kRequestIdle, WaitBoundCore.kUndefined })
            Check(!WaitBoundCore.Ghost(true, false, false, false, st), "gig set-up state " + st + ": never a ghost while its Sim lives");
        Check(WaitBoundCore.Ghost(false, false, true, true, WaitBoundCore.kRouting), "Sim gone: ghost in any state");
        Check(!WaitBoundCore.Ghost(true, false, true, true, WaitBoundCore.kPlaying), "playing jammer: no ghost");
        Check(WaitBoundCore.Ghost(true, false, false, true, WaitBoundCore.kPlaying), "plays that instrument in another jam: ghost here");
        Check(WaitBoundCore.Ghost(true, false, true, false, WaitBoundCore.kPlaying), "its Sim runs something else: ghost");
        Check(!WaitBoundCore.Drives(false, WaitBoundCore.kReadyToPlay) && !WaitBoundCore.Drives(true, WaitBoundCore.kPlaying) && WaitBoundCore.Drives(false, WaitBoundCore.kPendingExit), "the update runs only for a live first entry in the play loop");
        Check(WaitBoundCore.LeaveWrite(WaitBoundCore.kPendingExit) == WaitBoundCore.kExited && WaitBoundCore.LeaveWrite(WaitBoundCore.kSweetRequested) == WaitBoundCore.kPlaying
            && WaitBoundCore.LeaveWrite(WaitBoundCore.kSweetPlaying) == WaitBoundCore.kPlaying && WaitBoundCore.LeaveWrite(WaitBoundCore.kPlaying) == -1 && WaitBoundCore.LeaveWrite(WaitBoundCore.kRouting) == -1, "leave writes are the update's");
        Check(!WaitBoundCore.LeaveHeld(WaitBoundCore.kPlaying) && !WaitBoundCore.LeaveHeld(WaitBoundCore.kExited) && !WaitBoundCore.LeaveHeld(WaitBoundCore.kRouting), "leave not held outside the loop states");
        // ---- extinguish
        Check(!WaitBoundCore.ExtinguishHeld(false, true, false) && !WaitBoundCore.ExtinguishHeld(true, false, false) && !WaitBoundCore.ExtinguishHeld(true, true, true) && WaitBoundCore.ExtinguishHeld(true, true, false), "extinguish held: marked and outfit not ready");
        Check(WaitBoundCore.ExtinguishCap(15f, 15f) == 30f && WaitBoundCore.ExtinguishCap(0f, 15f) == 30f && WaitBoundCore.ExtinguishCap(float.NaN, float.NaN) == 16f && WaitBoundCore.ExtinguishCap(20f, 0f) == 21f, "extinguish cap: EA's time plus the margin, bad values guarded");
        {
            long m = -1, h = -1; int v = 0; long t;
            for (t = 0; t < 3000 && v != FlagWaitCore.kCap && v != FlagWaitCore.kOwnerGone; t += 30) v = FlagWaitCore.Step(WaitBoundCore.ExtinguishHeld(true, true, false), true, true, t, 60, 1800, ref m, ref h);
            Check(v == FlagWaitCore.kCap && t - 30 == 1800, "burning Sim's side runs: only the cap (30 sim-min) ends the wait");
            m = -1; h = -1; v = 0;
            for (t = 0; t < 3000 && v != FlagWaitCore.kCap && v != FlagWaitCore.kOwnerGone; t += 30) v = FlagWaitCore.Step(true, true, false, t, 60, 1800, ref m, ref h);
            Check(v == FlagWaitCore.kOwnerGone && t - 30 == 60, "burning Sim's side gone: ended after the grace");
        }
        Check(WaitBoundCore.JamCap(20f) == 20f && WaitBoundCore.JamCap(0f) == 1f && WaitBoundCore.JamCap(float.NaN) == 1f, "jam cap guarded");
        // ---- watcher liveness (also flagwait's)
        Check(!WaitBoundCore.WatcherDead(1000, 970, 600) && !WaitBoundCore.WatcherDead(1570, 970, 600) && WaitBoundCore.WatcherDead(1571, 970, 600), "watcher dead only past the limit");
        Check(WaitBoundCore.WatcherDead(100, 970, 600), "clock went back (another world): dead");
        Check(!WaitBoundCore.WatcherDead(970, 970, 600), "paused game (clock stands): alive");

        if (sFails > 0) { Console.WriteLine("waitbound selftest: " + sFails + " FAIL"); Environment.Exit(1); }
        Console.WriteLine("waitbound selftest: ok");
    }
}
