using System;
using Ts3Fixes;

// Offline checks of DiscSkillThrowCore (mods/ts3fixes/src/DiscSkillThrowCore.cs, docs/2746). Athletic has levels 0-10.
static class DiscSkillThrowTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // EA's integer division: 0 below the top level, 1 at it
        for (int l = -1; l <= 9; l++) Check(DiscSkillThrowCore.EaChance(l, 10) == 0f, "EA chance 0 at level " + l);
        Check(DiscSkillThrowCore.EaChance(10, 10) == 1f, "EA chance 1 at level 10");
        // the float chance
        Check(DiscSkillThrowCore.Chance(5, 10) == 0.5f, "level 5: 0.5");
        Check(DiscSkillThrowCore.Chance(1, 10) == 0.1f, "level 1: 0.1");
        Check(DiscSkillThrowCore.Chance(0, 10) == 0.1f && DiscSkillThrowCore.Chance(-1, 10) == 0.1f, "EA's floor of 1: level 0 and an unlearned skill roll 0.1");
        Check(DiscSkillThrowCore.Chance(9, 10) == 0.9f, "level 9: 0.9");
        Check(DiscSkillThrowCore.Chance(10, 10) == 1f && DiscSkillThrowCore.Chance(12, 10) == 1f, "top level and above: 1");
        Check(DiscSkillThrowCore.Chance(3, 0) == 1f && DiscSkillThrowCore.EaChance(3, 0) == 1f, "no top level: 1 both ways (no division by zero)");
        // where the two differ
        for (int l = -1; l <= 9; l++) Check(DiscSkillThrowCore.Differs(l, 10), "differs at level " + l);
        Check(!DiscSkillThrowCore.Differs(10, 10) && !DiscSkillThrowCore.Differs(11, 10) && !DiscSkillThrowCore.Differs(3, 0), "same at the top level, above it, and with no top level");
        Check(DiscSkillThrowCore.Level(-1) == 1 && DiscSkillThrowCore.Level(0) == 1 && DiscSkillThrowCore.Level(7) == 7, "Level floor");
        Console.WriteLine("discskillthrow selftest: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
