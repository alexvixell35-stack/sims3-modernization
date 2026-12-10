using System;
using Ts3Fixes;

// Offline checks of ReachMemoCore (the shared reach memo, docs/721: windowreachmemo(hh) docs/714, reachmemofire(hh), reachmemodish(hh)).
static class ReachMemoTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        const int Ea = ReachMemoCore.kEa, Would = ReachMemoCore.kWould, Skip = ReachMemoCore.kSkip;
        // the window case: the spread probe re-plans a window with no destination
        Check(ReachMemoCore.Decide(true, true, false, true, false) == Skip, "probe, memo hit, on: skip");
        Check(ReachMemoCore.Decide(true, true, true, true, false) == Skip, "probe routed as the selected Sim: the probe switch decides");
        Check(ReachMemoCore.Decide(true, true, false, false, true) == Would, "probe, only hh on: would");
        Check(ReachMemoCore.Decide(true, false, true, true, false) == Would, "household extinguish, only NPC switch: would");
        Check(ReachMemoCore.Decide(true, false, true, true, true) == Skip, "household extinguish, both on: skip");
        Check(ReachMemoCore.Decide(true, false, true, false, true) == Would, "household extinguish, only hh on: would (hh needs the base)");
        Check(ReachMemoCore.Decide(true, false, false, true, false) == Skip, "NPC extinguish, on: skip");
        Check(ReachMemoCore.Decide(true, false, false, false, true) == Would, "NPC extinguish, only hh on: would");
        for (int m = 0; m < 16; m++)
            Check(ReachMemoCore.Decide(false, (m & 1) != 0, (m & 2) != 0, (m & 4) != 0, (m & 8) != 0) == Ea, "no memo: EA plans, mask " + m);
        // what is remembered (RoutePlanResultType values)
        Check(ReachMemoCore.Remember(10, ReachMemoCore.kMaskWindow), "window: no destination kept");
        for (int t = 0; t < 19; t++)
            if (t != 10) Check(!ReachMemoCore.Remember(t, ReachMemoCore.kMaskWindow), "window: type " + t + " not kept");
        int[] fireKept = { 10, 15, 16, 18 };
        for (int t = 0; t < 19; t++)
            Check(ReachMemoCore.Remember(t, ReachMemoCore.kMaskFire) == (Array.IndexOf(fireKept, t) >= 0), "fire: type " + t);
        Check(!ReachMemoCore.Remember(1, ReachMemoCore.kMaskFire) && ReachMemoCore.Remember(1, 2), "the mask decides (success only when a mask names it)");
        Check(!ReachMemoCore.Remember(-1, -1) && !ReachMemoCore.Remember(40, -1), "out-of-range types never kept");
        // freshness
        Check(ReachMemoCore.Fresh(100, 90, 30, true, true), "10 min old, 30 min ttl: fresh");
        Check(!ReachMemoCore.Fresh(130, 90, 30, true, true), "40 min old: stale");
        Check(!ReachMemoCore.Fresh(100, 90, 30, false, true), "target moved: stale");
        Check(!ReachMemoCore.Fresh(100, 90, 30, true, false), "build / buy, lock or fire set changed (stamp): stale");
        Check(!ReachMemoCore.Fresh(50, 90, 30, true, true), "clock went back (other save): stale");
        Check(ReachMemoCore.Fresh(100, 80, 0, true, true) && !ReachMemoCore.Fresh(130, 90, -5, true, true), "bad tuning: 30 min");
        Check(!ReachMemoCore.Fresh(5000, 10, 99999, true, true), "absurd tuning: 30 min");
        // the fire set stamp part
        ulong a = 0x374A00554313DC00UL, b = 0x374A00554313DD10UL, c = 0x374A00554313DE20UL;
        Check(ReachMemoCore.FireSet(new ulong[] { a, b }) == ReachMemoCore.FireSet(new ulong[] { b, a }), "fire set: order free");
        Check(ReachMemoCore.FireSet(new ulong[] { a, b }) != ReachMemoCore.FireSet(new ulong[] { a }), "fire set: a fire put out changes it");
        Check(ReachMemoCore.FireSet(new ulong[] { a, b }) != ReachMemoCore.FireSet(new ulong[] { a, c }), "fire set: one out, another lit changes it");
        Check(ReachMemoCore.FireSet(null) == 0 && ReachMemoCore.FireSet(new ulong[0]) == 0, "fire set: none");
        // which stamp an answer follows
        Check(ReachMemoCore.PathType(16) && ReachMemoCore.PathType(18), "no path, locked portal: path answers (lot-wide stamp)");
        Check(!ReachMemoCore.PathType(10) && !ReachMemoCore.PathType(15), "no destination, all obstructed: place answers (room stamp)");
        // reachmemodish: the household switch works only with the base switch on
        Check(ReachMemoCore.DecideGated(true, false, true, false) == Skip, "dish, NPC, base on: skip");
        Check(ReachMemoCore.DecideGated(true, true, true, false) == Would, "dish, household, only base on: would");
        Check(ReachMemoCore.DecideGated(true, true, true, true) == Skip, "dish, household, base and hh on: skip");
        Check(ReachMemoCore.DecideGated(true, true, false, true) == Would, "dish, household, only hh on: would (gated by the base)");
        Check(ReachMemoCore.DecideGated(true, false, false, true) == Would, "dish, NPC, only hh on: would");
        // reachmemopuddle (docs/721 §7): the mask and the autonomy test's "every valid puddle remembered"
        Check(ReachMemoCore.Remember(ReachMemoCore.kNoDestination, ReachMemoCore.kMaskPuddle) && ReachMemoCore.Remember(ReachMemoCore.kNoPath, ReachMemoCore.kMaskPuddle)
            && ReachMemoCore.Remember(ReachMemoCore.kPortalLocked, ReachMemoCore.kMaskPuddle), "puddle: no destination, no path, locked portal kept");
        Check(!ReachMemoCore.Remember(ReachMemoCore.kAllObstructed, ReachMemoCore.kMaskPuddle) && !ReachMemoCore.Remember(3, ReachMemoCore.kMaskPuddle)
            && !ReachMemoCore.Remember(0, ReachMemoCore.kMaskPuddle), "puddle: obstructed (a dropped object), aborted, success not kept");
        Check(ReachMemoCore.AllRemembered(2, 2) && !ReachMemoCore.AllRemembered(3, 2), "puddle: refused only when every valid puddle is remembered");
        Check(!ReachMemoCore.AllRemembered(0, 0), "puddle: no valid puddle: EA's answer");
        for (int m = 0; m < 8; m++)
            Check(ReachMemoCore.DecideGated(false, (m & 1) != 0, (m & 2) != 0, (m & 4) != 0) == Ea, "dish, no memo: EA plans, mask " + m);
        int[] dishKept = { 10, 16, 18 };
        for (int t = 0; t < 19; t++)
            Check(ReachMemoCore.Remember(t, ReachMemoCore.kMaskDish) == (Array.IndexOf(dishKept, t) >= 0), "dish: type " + t);
        Check(ReachMemoCore.OnePlan(1) && !ReachMemoCore.OnePlan(0) && !ReachMemoCore.OnePlan(2), "dish: kept only after exactly one plan of the probe");
        Console.WriteLine((sFail == 0 ? "OK" : "FAIL") + " reachmemo: " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
