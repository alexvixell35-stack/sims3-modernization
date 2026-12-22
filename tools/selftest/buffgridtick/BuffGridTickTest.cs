using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of BuffGridTickCore (mods/ts3fixes/src/BuffGridTick.cs, docs/1040). A fake simulator runs the shipped core:
// Rule 2 = v0.3.5, Rule 1 = PR 1178, Rule 0 = ours. Each scenario ends with "panel shows what the selected Sim has".
static class BuffGridTickTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    class Sim { public int Real; public string Name; }

    class Env
    {
        public uint Clock;
        public Sim Cur;               // the selected Sim (the model's current SimInfo)
        public int Panel;             // buff count the grid shows
        public bool RunQueued, RunLost, LoseNext, WatchQueued, ThrowUpdate, ThrowRebuild;
        public int Updates;           // game rebuilds started by the core's Update
        public int Failed;            // Count(2): failures the smoke rule reads
        public int WatchGen;          // the rebuild number the (single) queued watchdog watches
        public BuffGridTickCore C = new BuffGridTickCore();

        public Env(int rule)
        {
            C.Rule = rule;
            C.Now = delegate { return Clock; };
            C.TaskAlive = delegate { return RunQueued; };
            C.ClearTask = delegate { RunQueued = false; };
            C.QueueRun = delegate { RunQueued = true; RunLost = LoseNext; LoseNext = false; };
            C.QueueWatch = delegate { WatchQueued = true; WatchGen = C.Gen; };
            C.Count = delegate(int k) { if (k == 2) Failed++; };
            C.Current = delegate { return Cur; };
            C.RebuildNow = delegate(object i) { if (ThrowRebuild) throw new InvalidOperationException("rebuild"); Ea((Sim)i); };
            C.Update = delegate(object i)
            {
                Updates++;
                if (ThrowUpdate) return "InvalidOperationException: update";
                Ea((Sim)i);  // UpdateSimInfo raises the event; EA's handler below ignores a Sim that is not selected
                return null;
            };
        }

        void Ea(Sim s) { if (s == Cur) Panel = s.Real; }   // SimDisplay.OnBuffsChanged: only the selected Sim
        public void Change(Sim s, int d) { s.Real += d; C.Changed(s); }   // the hook sees every Sim
        public void Switch(Sim s) { Cur = s; Panel = s.Real; }            // SimChanged: PopulateBuffGrid at once
        public void Frame(int ms)
        {
            Clock = unchecked(Clock + (uint)ms * 1000);
            if (RunQueued && !RunLost) C.Run();
            if (WatchQueued && !C.WatchStep(WatchGen)) WatchQueued = false;
        }
        // one task-loop round in EA's order (hash buckets, docs/341 H11): the watchdog may be visited before the rebuild
        public void WatchFirst(int ms)
        {
            Clock = unchecked(Clock + (uint)ms * 1000);
            if (WatchQueued && !C.WatchStep(WatchGen)) WatchQueued = false;
            if (RunQueued && !RunLost) C.Run();
        }
        public void WatchOnly() { if (WatchQueued && !C.WatchStep(WatchGen)) WatchQueued = false; }   // a round in which Run was not reached
        public void Frames(int n, int ms) { for (int i = 0; i < n; i++) Frame(ms); }
        public bool Ok { get { return Panel == Cur.Real; } }
    }

    static Env New(int rule, uint t0, out Sim a, out Sim b)
    {
        Env e = new Env(rule) { Clock = t0 };
        a = new Sim { Real = 3, Name = "A" }; b = new Sim { Real = 2, Name = "B" };
        e.Switch(a);
        return e;
    }

    static void Expect(string name, bool[] ok, Func<int, bool> run)
    {
        for (int r = 2; r >= 0; r--) Check(run(r) == ok[r], name + " rule " + r + " expected " + (ok[r] ? "panel matches" : "panel stuck"));
    }
    //                                   rule: 0     1      2
    static readonly bool[] Pass = { true, true, true };

    static int Main()
    {
        Sim a, b;
        Env e;

        Expect("normal fold: two changes in a frame, one rebuild", Pass, r =>
        {
            e = New(r, 1000, out a, out b); e.Change(a, 1); e.Change(a, -1); e.Change(a, 1); e.Frame(16);
            return e.Ok && e.Updates == 1;
        });
        Expect("selected Sim changes again after the frame ran", Pass, r =>
        {
            e = New(r, 1000, out a, out b); e.Change(a, 1); e.Frame(16); e.Change(a, 1); e.Frame(16);
            return e.Ok && e.Updates == 2;
        });
        // stale rebuild: the queued task never runs, the Sim changes again later
        Expect("lost rebuild, then another change of the same Sim", new[] { true, true, false }, r =>
        {
            e = New(r, 1000, out a, out b); e.LoseNext = true; e.Change(a, 1); e.Frames(5, 16); e.Frame(300);
            e.Change(a, 1); e.Frames(3, 16); return e.Ok;
        });
        Expect("lost rebuild, NO further change", new[] { true, false, false }, r =>
        {
            e = New(r, 1000, out a, out b); e.LoseNext = true; e.Change(a, 1); e.Frames(30, 16); return e.Ok;
        });
        Expect("lost rebuild, change inside 250 ms folds, none after", new[] { true, false, false }, r =>
        {
            e = New(r, 1000, out a, out b); e.LoseNext = true; e.Change(a, 1); e.Frame(100); e.Change(a, 1); e.Frames(40, 16); return e.Ok;
        });
        // clock wrap: queued 100 ms before the 32-bit wrap
        Expect("clock wraps while a rebuild is lost", new[] { true, false, false }, r =>
        {
            e = New(r, uint.MaxValue - 100000, out a, out b); e.LoseNext = true; e.Change(a, 1); e.Frames(40, 16); return e.Ok;
        });
        Expect("clock wraps, normal rebuild", Pass, r =>
        {
            e = New(r, uint.MaxValue - 5000, out a, out b); e.Change(a, 1); e.Change(a, 1); e.Frame(16); return e.Ok && e.Updates == 1;
        });
        // a long frame: 5 s pass with no frame, then the Sim changes again; the old task runs late and must do nothing wrong
        Expect("5 s hitch between change and frame", Pass, r =>
        {
            e = New(r, 1000, out a, out b); e.Change(a, 1); e.Clock += 5000000; e.Change(a, 1); e.Frames(3, 16); return e.Ok;
        });
        // the clock jumps backwards (should not happen): treated as stale, rebuilt at once
        Expect("clock steps back", new[] { true, true, false }, r =>
        {
            e = New(r, 5000000, out a, out b); e.LoseNext = true; e.Change(a, 1); e.Clock = 1000; e.Change(a, 1); e.Frames(3, 16); return e.Ok;
        });
        // Sim switch while queued
        Expect("Sim switch while a rebuild is queued", Pass, r =>
        {
            e = New(r, 1000, out a, out b); e.Change(a, 1); e.Switch(b); e.Frames(3, 16); e.Change(b, 1); e.Frame(16); return e.Ok;
        });
        Expect("Sim switch back and forth", Pass, r =>
        {
            e = New(r, 1000, out a, out b); e.Change(a, 1); e.Switch(b); e.Switch(a); e.Frames(3, 16); return e.Ok;
        });
        // other Sims: the hook sees every household Sim and visitor
        Expect("A then B in one frame (A selected)", new[] { true, false, false }, r =>
        {
            e = New(r, 1000, out a, out b); e.Change(a, -1); e.Change(b, 1); e.Frames(3, 16); return e.Ok;
        });
        Expect("B then A in one frame (control)", Pass, r =>
        {
            e = New(r, 1000, out a, out b); e.Change(b, 1); e.Change(a, -1); e.Frames(3, 16); return e.Ok;
        });
        Expect("A lost over 250 ms, then B changes", new[] { true, false, false }, r =>
        {
            e = New(r, 1000, out a, out b); e.LoseNext = true; e.Change(a, 1); e.Clock += 300000; e.Change(b, 1); e.Frames(3, 16); return e.Ok;
        });
        Expect("B alone changes, A untouched", Pass, r =>
        {
            e = New(r, 1000, out a, out b); e.Change(b, 1); e.Frames(3, 16); return e.Ok && (r != 0 || e.Updates == 0);
        });
        // household list rebuilt while queued: the selected Sim's SimInfo object is replaced
        Expect("household list rebuilt while queued", new[] { true, false, false }, r =>
        {
            e = New(r, 1000, out a, out b); e.Change(a, 1); Sim a2 = new Sim { Real = a.Real, Name = "A2" }; e.Cur = a2; e.Frames(3, 16); return e.Ok;
        });
        // exceptions
        Expect("rebuild throws", new[] { true, false, false }, r =>
        {
            e = New(r, 1000, out a, out b); e.ThrowUpdate = true; e.Change(a, 1); e.Frames(3, 16); return e.Ok;
        });
        {
            e = New(0, 1000, out a, out b); e.ThrowUpdate = true; e.ThrowRebuild = true; e.Change(a, 1); e.Frames(3, 16);
            Check(!e.C.Pending && e.C.LastError != null && e.C.LastError.Contains("direct rebuild"), "update and direct rebuild both throw: no crash, error kept, nothing pending");
            e.ThrowUpdate = false; e.ThrowRebuild = false; e.Change(a, 1); e.Frames(3, 16);
            Check(e.Ok, "the next change after a double failure rebuilds");
        }
        // no model
        {
            e = New(0, 1000, out a, out b); e.Cur = null; e.Change(a, 1);
            Check(!e.C.Pending, "no current SimInfo: passes straight to the game");
        }
        // trace log: only when on
        {
            e = New(0, 1000, out a, out b); e.Change(a, 1); e.Frame(16);
            Check(e.C.Log() == "", "trace off: nothing recorded");
            e.C.Trace = true; e.Change(a, 1); e.Change(b, 1); e.Frame(16);
            Check(e.C.Log().Contains("queue") && e.C.Log().Contains("other sim") && e.C.Log().Contains("run"), "trace on: queue, other sim, run recorded");
        }

        // the update error stays in LastError after the direct rebuild saved the panel
        {
            e = New(0, 1000, out a, out b); e.ThrowUpdate = true; e.Change(a, 1); e.Frames(3, 16);
            Check(e.Ok && e.C.LastError != null && e.C.LastError.Contains("update"), "failed update: panel rebuilt directly, the update error is kept");
        }
        // the watchdog is rule 0 only, and waits for StaleSteps task rounds
        {
            e = New(1, 1000, out a, out b); e.LoseNext = true; e.Change(a, 1); e.Clock += 400000;
            Check(!e.C.WatchStep(e.C.Gen) && e.C.Pending, "rule 1: the watchdog does not run the lost rebuild");
            e = New(0, 1000, out a, out b); e.LoseNext = true; e.Change(a, 1); e.Clock += 100000;
            Check(e.C.WatchStep(e.C.Gen) && e.C.Pending, "rule 0: the watchdog waits until the rebuild missed StaleSteps rounds");
        }
        // task rounds, not real time (1220, docs/1040): EA's walk resumes in hash order under a real-time budget
        {
            // (a) Run late after 2 rounds and 2 s of real time (a save block, a long rotation): no failure, one rebuild
            e = New(0, 1000, out a, out b); e.Change(a, 1); e.Clock += 2000000; e.WatchOnly(); e.WatchOnly(); e.Clock += 10000000;
            e.Change(a, 1); e.Frames(2, 16);
            Check(e.Ok && e.Failed == 0 && e.Updates == 1 && e.C.LastError == null, "late Run within 2 rounds and 12 s: folds, runs once, failed 0");
            // (b) Run held: the watchdog runs it on the 3rd round, one real failure
            e = New(0, 1000, out a, out b); e.LoseNext = true; e.Change(a, 1); e.Frames(2, 16);
            Check(!e.Ok && e.C.Pending && e.Failed == 0, "held Run, 2 rounds: still waiting, failed 0");
            e.Frame(16);
            Check(e.Ok && !e.C.Pending && e.Failed == 1 && e.C.LastError.Contains("3 task rounds; run by the watchdog"), "held Run, 3rd round: watchdog rebuilds, failed 1");
            // (c) Run held 3 rounds with the watchdog not yet stepping again: a change after 3 steps is not joined, rebuilt at once
            e = New(0, 1000, out a, out b); e.LoseNext = true; e.Change(a, 1); e.C.WatchSteps = BuffGridTickCore.StaleSteps; e.Change(a, 1);
            Check(e.Ok && !e.C.Pending && e.Failed == 1 && e.C.LastError.Contains("3 task rounds; rebuilt at once"), "change after 3 rounds refused the join: rebuilt at once, failed 1");
            // (d) watchdog visited before Run in each round (hash order): no failure
            e = New(0, 1000, out a, out b); e.Change(a, 1); e.WatchFirst(16); e.Change(a, 1); e.WatchFirst(16); e.WatchFirst(16);
            Check(e.Ok && e.Failed == 0 && e.Updates == 2, "watchdog before Run in the round: no failure");
            // (e) a second change before Run joins the queued rebuild even after 2 rounds
            e = New(0, 1000, out a, out b); e.Change(a, 1); e.WatchOnly(); e.WatchOnly(); e.Change(a, 1); e.Frame(16);
            Check(e.Ok && e.Failed == 0 && e.Updates == 1 && !e.C.Pending, "second change before Run: joins, one rebuild");
            // (f) late Run after the watchdog ran it: skipped, no second rebuild, nothing pending
            e = New(0, 1000, out a, out b); e.Change(a, 1); e.WatchOnly(); e.WatchOnly(); e.WatchOnly(); int u = e.Updates; e.C.Run();
            Check(e.Ok && e.Failed == 1 && u == 1 && e.Updates == 1 && !e.C.Pending, "late Run after the watchdog: skipped, rebuilt once");
            // (g) an old watchdog (earlier rebuild) does not count rounds of a newer one
            e = New(0, 1000, out a, out b); e.Change(a, 1); int g1 = e.C.Gen; e.Frame(16); e.Change(a, 1);
            Check(!e.C.WatchStep(g1) && e.C.WatchSteps == 0 && e.C.Pending, "old watchdog stops without counting a round of the new rebuild");
            // (h) the round count restarts for every new rebuild
            e = New(0, 1000, out a, out b); e.Change(a, 1); e.WatchOnly(); e.WatchOnly(); e.C.Run(); e.Change(a, 1);
            Check(e.C.WatchSteps == 0 && e.C.Pending && e.Failed == 0, "new rebuild starts at 0 rounds");
        }
        Console.WriteLine("buffgridtick: " + sRun + " checks, " + sFail + " FAIL");
        return sFail == 0 ? 0 : 1;
    }
}
