using System;
using Ts3Fixes;

// Offline checks of BasementSweepCore (randposbasement, sprinklersnowshelter; docs/728; basementgreet, docs/748).
static class BasementSweepTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        const int Ea = BasementSweepCore.kEa, Would = BasementSweepCore.kWould, Run = BasementSweepCore.kRun;
        // randposbasement
        Check(BasementSweepCore.DecideRandPos(true, false, true, -1) == Run, "basement lot, inside allowed, no floor list, on: run");
        Check(BasementSweepCore.DecideRandPos(false, false, true, -1) == Would, "same, off: would");
        Check(BasementSweepCore.DecideRandPos(true, false, true, 0) == Ea, "no basement: EA's list");
        Check(BasementSweepCore.DecideRandPos(true, true, true, -2) == Ea, "caller's own floor list: kept");
        Check(BasementSweepCore.DecideRandPos(true, false, false, -2) == Ea, "outdoor-only pick: kept");
        sbyte[] l = BasementSweepCore.Levels(-1);
        Check(l.Length == 6 && l[0] == -1 && l[5] == 4, "-1: levels -1..4");
        l = BasementSweepCore.Levels(-3);
        Check(l.Length == 8 && l[0] == -3 && l[3] == 0 && l[7] == 4, "-3: levels -3..4");
        bool hasEa = true;
        for (int b = 0; b <= 4; b++) hasEa &= Array.IndexOf(BasementSweepCore.Levels(-2), (sbyte)b) >= 0;
        Check(hasEa, "EA's 0..4 always kept");
        Check(BasementSweepCore.Levels(-100)[0] == BasementSweepCore.kDeepest, "bad lowest read: capped");
        Check(BasementSweepCore.Levels(3).Length == 5 && BasementSweepCore.Levels(3)[0] == 0, "positive lowest: EA's 0..4");
        Check(BasementSweepCore.KeepBasementPoint(-1, 5) && !BasementSweepCore.KeepBasementPoint(-1, 0) && !BasementSweepCore.KeepBasementPoint(-1, -1), "basement point kept only in a room");
        Check(BasementSweepCore.KeepBasementPoint(0, 0) && BasementSweepCore.KeepBasementPoint(2, -1), "level 0 and up: always EA's answer");
        // sprinklersnowshelter
        Check(BasementSweepCore.DecideSnow(true, true, true, true, true) == Run, "sheltered auto-water sprinkler under snow, on: run");
        Check(BasementSweepCore.DecideSnow(false, true, true, true, true) == Would, "same, off: would");
        Check(BasementSweepCore.DecideSnow(true, true, true, true, false) == Ea, "outdoor sprinkler under snow: EA's skip");
        Check(BasementSweepCore.DecideSnow(true, true, false, true, true) == Ea, "no snow: EA ran it");
        Check(BasementSweepCore.DecideSnow(true, false, true, true, true) == Ea, "no Seasons: EA ran it");
        Check(BasementSweepCore.DecideSnow(true, true, true, false, true) == Ea, "not auto-water, already on or changing: nothing");
        // shared basement-level rule
        Check(BasementSweepCore.IsBasementLevel(-1, -1) && BasementSweepCore.IsBasementLevel(-1, -3), "level -1 on a lot down to -1 / -3: basement");
        Check(!BasementSweepCore.IsBasementLevel(-1, 0), "level -1 on a lot with no basement: not (pool water)");
        Check(!BasementSweepCore.IsBasementLevel(-3, -2), "below the lot's lowest level: not");
        Check(!BasementSweepCore.IsBasementLevel(0, -2) && !BasementSweepCore.IsBasementLevel(2, -2), "level 0 and up: not");
        Check(!BasementSweepCore.IsBasementLevel(-20, -40), "below kDeepest: not");
        // basementgreet(hh)
        Check(BasementSweepCore.DecideGreet(true, -1, -1, false) == Run, "visitor inside on a basement level, on: greet");
        Check(BasementSweepCore.DecideGreet(false, -1, -1, false) == Would, "same, off: would");
        Check(BasementSweepCore.DecideGreet(true, -1, -1, true) == Ea, "swimmer on level -1: EA's skip kept");
        Check(BasementSweepCore.DecideGreet(true, -1, 0, false) == Ea, "level -1 with no basement (pool): EA's skip kept");
        Check(BasementSweepCore.DecideGreet(true, 0, -1, false) == Ea && BasementSweepCore.DecideGreet(true, 1, -1, false) == Ea, "level 0 and up: EA's own test");
        Console.WriteLine("basementsweep selftest: " + (sRun - sFail) + "/" + sRun + " ok");
        return sFail == 0 ? 0 : 1;
    }
}
