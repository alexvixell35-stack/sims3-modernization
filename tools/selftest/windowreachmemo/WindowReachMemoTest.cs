using System;
using Ts3Fixes;

// Offline checks of WindowReachMemoCore (windowreachmemo / windowreachmemohh, docs/714).
static class WindowReachMemoTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        const int Ea = WindowReachMemoCore.kEa, Would = WindowReachMemoCore.kWould, Skip = WindowReachMemoCore.kSkip;
        // the reported case: the spread probe re-plans a window with no destination
        Check(WindowReachMemoCore.Decide(true, true, false, true, false) == Skip, "probe, memo hit, on: skip");
        Check(WindowReachMemoCore.Decide(true, true, true, true, false) == Skip, "probe routed as the selected Sim: the probe switch decides");
        Check(WindowReachMemoCore.Decide(true, true, false, false, true) == Would, "probe, only hh on: would");
        Check(WindowReachMemoCore.Decide(true, false, true, true, false) == Would, "household extinguish, only NPC switch: would");
        Check(WindowReachMemoCore.Decide(true, false, true, true, true) == Skip, "household extinguish, both on: skip");
        Check(WindowReachMemoCore.Decide(true, false, true, false, true) == Would, "household extinguish, only hh on: would (hh needs the base)");
        Check(WindowReachMemoCore.Decide(true, false, false, true, false) == Skip, "NPC extinguish, on: skip");
        for (int m = 0; m < 16; m++)
            Check(WindowReachMemoCore.Decide(false, (m & 1) != 0, (m & 2) != 0, (m & 4) != 0, (m & 8) != 0) == Ea, "no memo: EA plans, mask " + m);
        // what is remembered
        Check(WindowReachMemoCore.Remember(true) && !WindowReachMemoCore.Remember(false), "only a no-destination answer");
        // freshness
        Check(WindowReachMemoCore.Fresh(100, 90, 30, true), "10 min old, 30 min ttl: fresh");
        Check(!WindowReachMemoCore.Fresh(130, 90, 30, true), "40 min old: stale");
        Check(!WindowReachMemoCore.Fresh(100, 90, 30, false), "window moved: stale");
        Check(!WindowReachMemoCore.Fresh(50, 90, 30, true), "clock went back (other save): stale");
        Check(WindowReachMemoCore.Fresh(100, 80, 0, true) && !WindowReachMemoCore.Fresh(130, 90, -5, true), "bad tuning: 30 min");
        Check(!WindowReachMemoCore.Fresh(5000, 10, 99999, true), "absurd tuning: 30 min");
        Console.WriteLine((sFail == 0 ? "OK" : "FAIL") + " windowreachmemo: " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
