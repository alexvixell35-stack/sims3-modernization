// Offline self-check of the idlegap census rules (mods/ts3fixes/src/IdleGapCore.cs, docs/935).
using System;
using Ts3Fixes;

static class IdleGapTest
{
    static int sFail, sChecks;
    static void Check(bool ok, string what) { sChecks++; if (!ok) { sFail++; Console.WriteLine("FAIL: " + what); } }

    static int Main()
    {
        // classification order
        Check(IdleGapCore.Classify(true, false, false, false, false, false, false, 0, false) == IdleGapCore.kAutoOff, "empty, autonomy off");
        Check(IdleGapCore.Classify(true, true, true, false, false, false, false, 0, false) == IdleGapCore.kManager, "empty, in manager");
        Check(IdleGapCore.Classify(true, true, false, true, false, false, false, 0, false) == IdleGapCore.kReady, "empty, EA at once");
        Check(IdleGapCore.Classify(true, true, false, false, false, false, false, 0, false) == IdleGapCore.kDelay, "empty, EA delay");
        Check(IdleGapCore.Classify(false, true, false, false, false, true, false, 0, false) == IdleGapCore.kPosture, "transition before head");
        Check(IdleGapCore.Classify(false, true, false, false, false, false, false, 0, false) == IdleGapCore.kStart, "head not active");
        Check(IdleGapCore.Classify(false, true, false, false, true, false, true, 1, true) == IdleGapCore.kWalk, "walking wins over waits");
        Check(IdleGapCore.Classify(false, true, false, false, true, false, false, 1, true) == IdleGapCore.kWaitSocial, "social loop");
        Check(IdleGapCore.Classify(false, true, false, false, true, false, false, 2, false) == IdleGapCore.kWaitLine, "line loop");
        Check(IdleGapCore.Classify(false, true, false, false, true, false, false, 3, false) == IdleGapCore.kWaitOther, "other loop");
        Check(IdleGapCore.Classify(false, true, false, false, true, false, false, 0, true) == IdleGapCore.kSync, "partner sync");
        Check(IdleGapCore.Classify(false, true, false, false, true, false, false, 0, false) == IdleGapCore.kBusy, "busy");
        Check(IdleGapCore.WaitKind("SimQueue", "Sims3.Gameplay.ActorSystems") == 2, "SimQueue = line");
        Check(IdleGapCore.WaitKind("SocialInteraction", "Sims3.Gameplay.Socializing") == 1, "social ns");
        Check(IdleGapCore.WaitKind("ElevatorDoors", "Sims3.Gameplay.Objects.Elevator") == 3, "other");
        Check(IdleGapCore.WaitKind(null, null) == 3, "unknown");
        Check(IdleGapCore.Names.Length == IdleGapCore.kBuckets, "names");

        // totals, started heads, stuck spells
        IdleGapCore c = new IdleGapCore();
        object h1 = new object(), h2 = new object();
        for (int i = 0; i < 100; i++) c.Add(1, 1, IdleGapCore.kBusy, 0.2, h1, "A", "", "s1");
        for (int i = 0; i < 50; i++) c.Add(1, 1, IdleGapCore.kDelay, 0.2, null, "(EA delay)", "", "s1");
        for (int i = 0; i < 50; i++) c.Add(1, 1, IdleGapCore.kWaitLine, 0.2, h2, "UseToilet", "SimQueue.WaitForTurn", "s1");
        Check(Math.Abs(c.SimHours(1) - 40.0 / 60.0) < 1e-9, "sim-hours");
        Check(c.Started[1] == 2, "two heads started, got " + c.Started[1]);
        Check(c.StuckSpells == 0, "20 sim-min dead is not stuck");
        Check(Math.Abs(c.Callers["SimQueue.WaitForTurn"] - 10.0) < 1e-6, "caller minutes");
        string r = c.Report(1);
        Check(r.IndexOf("dead s/sim-h 1800") >= 0, "half dead = 1800 s per sim-hour: " + r);
        for (int i = 0; i < 300; i++) c.Add(2, 0, IdleGapCore.kStart, 0.2, null, "X", "", "s2");
        Check(c.StuckSpells == 1 && c.StuckOpen == 1, "60 sim-min dead = one stuck spell");
        c.Add(2, 0, IdleGapCore.kBusy, 0.2, h1, "X", "", "s2");
        Check(c.StuckOpen == 0 && c.StuckSpells == 1, "busy closes the spell");
        Check(c.Report(-1).StartsWith("sim-h "), "report both");
        c.Reset();
        Check(c.SimHours(0) == 0 && c.Callers.Count == 0 && c.StuckSpells == 0, "reset");
        // random: totals always add up
        Random rnd = new Random(7); IdleGapCore d = new IdleGapCore(); int n = 0;
        for (int i = 0; i < 200000; i++) { d.Add((ulong)rnd.Next(10), rnd.Next(2), rnd.Next(IdleGapCore.kBuckets), 0.2, rnd.Next(3) == 0 ? null : new object(), "h", rnd.Next(2) == 0 ? "c" + rnd.Next(1000) : "", "s"); n++; }
        Check(Math.Abs(d.SimHours(0) + d.SimHours(1) - n * 0.2 / 60.0) < 1e-6, "random totals");
        Check(d.Callers.Count <= 513, "caller table bounded");
        // handoffwake (HandoffWakeCore): edge-triggered, never spins, scope and period
        Check(HandoffWakeCore.Step(1, false, true, false) == HandoffWakeCore.kEnd, "hand-off met during the wait ends it");
        Check(HandoffWakeCore.Step(1, true, true, false) == HandoffWakeCore.kKeep, "true at start never ends a wait (no spin)");
        Check(HandoffWakeCore.Step(1, false, false, false) == HandoffWakeCore.kKeep, "not met: EA's wait");
        Check(HandoffWakeCore.Step(2, false, true, false) == HandoffWakeCore.kWould && HandoffWakeCore.Step(2, false, true, true) == HandoffWakeCore.kKeep, "compare mode counts once");
        Check(HandoffWakeCore.Step(0, false, true, false) == HandoffWakeCore.kKeep, "off: EA");
        Check(HandoffWakeCore.Mode(true, true, false, false) == 0 && HandoffWakeCore.Mode(true, false, true, false) == 1 && HandoffWakeCore.Mode(false, true, false, false) == 1 && HandoffWakeCore.Mode(false, false, true, true) == 2, "scope: hh needs handoffwakehh, NPC handoffwake");
        Check(HandoffWakeCore.PeriodMatch(2f, 2f) && !HandoffWakeCore.PeriodMatch(2f, 1f) && HandoffWakeCore.PeriodMatch(-1f, 3f) && !HandoffWakeCore.PeriodMatch(-1f, float.MaxValue), "period match");
        // a loop of polls: at most one early end per false->true change (simulated wait loop, condition flips at random)
        Random r2 = new Random(11); int ends = 0, flips = 0; bool cond = false;
        for (int i = 0; i < 100000; i++)
        {
            bool atStart = cond;
            bool next = r2.Next(5) == 0 ? !cond : cond; if (next && !cond) flips++; cond = next;
            if (HandoffWakeCore.Step(1, atStart, cond, false) == HandoffWakeCore.kEnd) ends++;
        }
        Check(ends <= flips, "early ends never outnumber real hand-offs: " + ends + " / " + flips);
        Console.WriteLine((sFail == 0 ? "PASS" : "FAIL") + " (" + sChecks + " checks)");
        return sFail == 0 ? 0 : 1;
    }
}
