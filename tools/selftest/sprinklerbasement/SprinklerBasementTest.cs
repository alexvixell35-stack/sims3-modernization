using System;
using Ts3Fixes;

// Offline checks of SprinklerBasementCore (sprinklerbasement, docs/745).
static class SprinklerBasementTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // EA's walk: for (sbyte b = level; b >= 0; b--); the fixed walk: down to min(0, level).
    static int EaCount(int level) { int n = 0; for (int b = level; b >= 0; b--) n++; return n; }

    static int Main()
    {
        Check(EaCount(-1) == 0, "EA's loop never runs on a basement tile (the bug)");
        Check(EaCount(0) == 1 && EaCount(2) == 3, "EA's loop covers ground and upper floors");
        Check(SprinklerBasementCore.Decide(true, 0) == SprinklerBasementCore.kEa, "ground: EA's walk, nothing added");
        Check(SprinklerBasementCore.Decide(false, 0) == SprinklerBasementCore.kEa, "ground, off: EA's walk, no would");
        Check(SprinklerBasementCore.Decide(true, 2) == SprinklerBasementCore.kEa, "upper floor: EA's walk");
        Check(SprinklerBasementCore.Decide(true, -1) == SprinklerBasementCore.kRun, "basement, on: walk");
        Check(SprinklerBasementCore.Decide(false, -1) == SprinklerBasementCore.kWould, "basement, off: would");
        Check(SprinklerBasementCore.Lowest(-1) == -1 && SprinklerBasementCore.Lowest(0) == 0 && SprinklerBasementCore.Lowest(3) == 0, "lowest = min(0, level)");
        int[] l = SprinklerBasementCore.Levels(-1);
        Check(l.Length == 1 && l[0] == -1, "basement -1: its own level only");
        l = SprinklerBasementCore.Levels(-3);
        Check(l.Length == 1 && l[0] == -3, "deeper basement: its own level only, never below");
        Check(SprinklerBasementCore.Levels(0).Length == 0 && SprinklerBasementCore.Levels(1).Length == 0, "ground and up: nothing added (no double sprinkle)");
        for (int lv = -4; lv <= 4; lv++)
            Check(EaCount(lv) + SprinklerBasementCore.Levels(lv).Length == lv - SprinklerBasementCore.Lowest(lv) + 1, "EA + fix walk every level from " + lv + " down to min(0, level) once");
        Console.WriteLine("sprinklerbasement selftest: " + (sRun - sFail) + "/" + sRun + " ok");
        return sFail == 0 ? 0 : 1;
    }
}
