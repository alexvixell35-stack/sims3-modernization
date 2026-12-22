using System;
using Ts3Fixes;

// Offline checks of StreakRadiusCore (mods/ts3fixes/src/StreakRadiusCore.cs, docs/2121). Shipped tuning (Sim+Streak):
// kMinRadiusToDance 2, kMaxRadiusToDance 8 (code defaults 2 and 6). EA's call passes (max, min).
static class StreakRadiusTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        Check(StreakRadiusCore.Swapped(8f, 2f), "min 8, max 2 is swapped");
        Check(!StreakRadiusCore.Swapped(2f, 8f), "min 2, max 8 is a band");
        Check(!StreakRadiusCore.Swapped(2f, -1f), "max -1 is EA's no-max form (RouteToObjectRadius)");
        Check(!StreakRadiusCore.Swapped(2f, 0f), "max 0 is not a radius");
        Check(!StreakRadiusCore.Swapped(3f, 3f), "equal radii: a ring, not swapped");
        Check(StreakRadiusCore.IsStreakCall(8f, 2f, 2f, 8f), "Streak's call with the shipped tuning");
        Check(StreakRadiusCore.IsStreakCall(6f, 2f, 2f, 6f), "Streak's call with the code defaults");
        Check(!StreakRadiusCore.IsStreakCall(2f, 8f, 2f, 8f), "a call already in order is left alone");
        Check(!StreakRadiusCore.IsStreakCall(8f, 3f, 2f, 8f), "another max: not Streak's call");
        Check(!StreakRadiusCore.IsStreakCall(7f, 2f, 2f, 8f), "another min: not Streak's call");
        Check(!StreakRadiusCore.IsStreakCall(2f, 8f, 8f, 2f), "tuning a mod already swapped (min 8, max 2): the call arrives in order, left alone");
        Check(!StreakRadiusCore.IsStreakCall(8f, 2f, 8f, 2f), "tuned max below tuned min: not a band, left alone");
        Check(!StreakRadiusCore.IsStreakCall(5f, 5f, 5f, 5f), "equal tuned radii: left alone");
        Console.WriteLine("streakradius selftest: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
