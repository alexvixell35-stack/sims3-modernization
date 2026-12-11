using System;
using Ts3Fixes;

// Offline self-check of mods/ts3fixes/src/RouteFailFlagCore.cs (routefailflagfix): the rule tables, then the two call
// sites as small models (the watchdog's failed-plan count, mopunreachable's run).
static class RouteFailFlagTest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    // RouteFixes.cs NotePlanResult: the failed-plan count of one Sim after a list of plans. 'F' failed plan, 'T' EA's
    // route-fail turn in place (succeeds, goal at the Sim), 'W' a successful plan to a goal 5 m away.
    static int WatchdogCount(bool on, string plans)
    {
        int count = 0;
        foreach (char p in plans)
        {
            if (p == 'F') { count++; continue; }
            bool turn = RouteFailFlagCore.Turn(true, p == 'T' ? 0f : 5f);
            if (RouteFailFlagCore.OkClears(on, on && turn)) count = 0;
        }
        return count;
    }

    // MopUnreachable.cs RunFixed over a list of tiles. 'R' reached and mopped, 'U' route failed (EA's DoRoute adds
    // RouteFailed), 'B' blocked (no exit reason), 'C' route failed and the Sim was cancelled too. MuStep and MuEndsFailed
    // are that file's rules, repeated here. Returns "mopped skipped endsRouteFailed".
    static string MopRun(bool on, string tiles)
    {
        int mopped = 0, skipped = 0;
        bool routeFailedReason = false, otherReason = false;
        foreach (char t in tiles)
        {
            bool routeFailed = t == 'U' || t == 'C', failed = routeFailed || t == 'B';
            if (routeFailed) routeFailedReason = true;
            if (t == 'C') otherReason = true;
            bool rff = routeFailed && on;
            bool cancelled = RouteFailFlagCore.MopCancelled(rff, routeFailed, routeFailedReason || otherReason, rff && routeFailedReason && !otherReason);
            int step = !failed ? 0 : !cancelled ? 2 : 1;  // MuStep(true, failed, cancelled)
            if (step == 1) break;
            if (step == 2) { if (rff) routeFailedReason = false; skipped++; continue; }
            mopped++;
        }
        if (skipped > 0 && mopped == 0 && !routeFailedReason && !otherReason) routeFailedReason = true;  // MuEndsFailed
        return mopped + " " + skipped + " " + (routeFailedReason ? "RouteFailed" : "-");
    }

    static int Main()
    {
        // RunLeavesLearnedOut: only with both switches on, an autonomous MopBurnt run
        for (int m = 0; m < 16; m++)
        {
            bool a = (m & 1) != 0, b = (m & 2) != 0, c = (m & 4) != 0, d = (m & 8) != 0;
            Check(RouteFailFlagCore.RunLeavesLearnedOut(a, b, c, d) == (m == 15), "RunLeavesLearnedOut row " + m);
        }
        // a turn in place: a known goal under 1 m from the Sim
        Check(RouteFailFlagCore.Turn(true, 0f) && RouteFailFlagCore.Turn(true, 0.99f), "goal at or near the Sim: a turn");
        Check(!RouteFailFlagCore.Turn(true, 1f) && !RouteFailFlagCore.Turn(true, 5f), "goal 1 m or more away: a route");
        Check(!RouteFailFlagCore.Turn(false, 0f), "unknown goal: not a turn (clears as before)");

        // off = as before, for every input
        for (int m = 0; m < 2; m++)
            Check(RouteFailFlagCore.OkClears(false, m != 0), "off: every successful plan clears (turn " + m + ")");
        for (int m = 0; m < 8; m++)
        {
            bool rf = (m & 1) != 0, any = (m & 2) != 0, only = (m & 4) != 0;
            Check(RouteFailFlagCore.MopCancelled(false, rf, any, only) == any, "off: any exit reason is a cancel (" + m + ")");
        }

        // on
        Check(!RouteFailFlagCore.OkClears(true, true) && RouteFailFlagCore.OkClears(true, false), "on: a turn keeps the count, a route clears it");
        Check(!RouteFailFlagCore.MopCancelled(true, true, true, true), "on: RouteFailed alone after a failed route is not a cancel");
        Check(RouteFailFlagCore.MopCancelled(true, true, true, false), "on: another reason beside it is a cancel");
        Check(RouteFailFlagCore.MopCancelled(true, false, true, true) && RouteFailFlagCore.MopCancelled(true, false, true, false), "on: a reason after a blocked tile is a cancel");
        Check(!RouteFailFlagCore.MopCancelled(true, true, false, false) && !RouteFailFlagCore.MopCancelled(true, false, false, false), "on: no reason is no cancel");

        // watchdog: ten failed routes, each followed by EA's turn (kRouteFailPlans is 10)
        string loop = "FFTFFTFFTFFTFFT";
        Check(WatchdogCount(false, loop) == 0, "watchdog, off: EA's turn drops the count every time (the miss)");
        Check(WatchdogCount(true, loop) == 10, "watchdog, on: ten failed plans add up through the turns");
        Check(WatchdogCount(true, loop + "W") == 0 && WatchdogCount(false, "FFW") == 0, "watchdog: a real route clears the count, on and off");
        Check(WatchdogCount(true, "FFFF") == 4 && WatchdogCount(false, "FFFF") == 4, "watchdog: failed plans with no turn count the same, on and off");

        // mop run: unreachable tiles among reachable ones
        Check(MopRun(false, "URUR") == "0 0 RouteFailed", "mop, off: the run ends at the first failed route (the miss)");
        Check(MopRun(true, "URUR") == "2 2 -", "mop, on: failed routes are skipped, the rest is mopped, no RouteFailed at the end");
        Check(MopRun(true, "UUU") == "0 3 RouteFailed", "mop, on: nothing mopped ends RouteFailed, as EA's run");
        Check(MopRun(true, "RUCR") == "1 1 RouteFailed" && MopRun(false, "RUCR") == "1 0 RouteFailed", "mop: a cancel still ends the run, on and off");
        Check(MopRun(true, "BRB") == "1 2 -" && MopRun(false, "BRB") == "1 2 -", "mop: blocked tiles are skipped as before, on and off");
        Check(MopRun(true, "RRR") == "3 0 -" && MopRun(false, "RRR") == "3 0 -", "mop: a clean run is the same, on and off");

        Console.WriteLine(sFail == 0 ? "routefailflagfix self-test: OK" : "routefailflagfix self-test: " + sFail + " FAILED");
        return sFail == 0 ? 0 : 1;
    }
}
