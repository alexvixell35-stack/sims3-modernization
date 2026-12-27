using System;
using Ts3Fixes;

// Offline checks of CelFix1214Core (mods/ts3fixes/src/CelFix1214Core.cs, docs/2054). Replays re-showing the meter.
static class CelFix1214Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        const float min = 1f, rate = 30f;
        // one attempt, meter shown at 3 h, 3 h again, 5 h
        float[] shows = { 3f, 3f, 5f };
        float ea = 0f, fix = 0f, applied = min;
        foreach (float e in shows)
        {
            ea += (uint)((e - min) * rate);  // EA: the whole span, every time
            uint o = CelFix1214Core.Owed(e, applied, min, rate);
            if (o > 0u) applied = e;
            fix += o;
        }
        Check(ea == 60f + 60f + 120f, "mutant (EA): drains 240 for 4 hours past min");
        Check(fix == 120f, "fix: charges (5 - 1) * 30 = 120 once");
        Check(CelFix1214Core.Owed(0.5f, min, min, rate) == 0u, "below the minimum: nothing");
        Check(CelFix1214Core.Owed(2f, min, min, rate) == 30u, "first show: EA's amount");
        Check(CelFix1214Core.Owed(2f, 2f, min, rate) == 0u, "same hour again: nothing");
        Check(CelFix1214Core.Owed(2.01f, 2f, min, rate) == 0u, "less than one point: nothing, stamp must not advance");
        Check(CelFix1214Core.Owed(1.5f, 1f, 1f, 30f) == 15u, "half hour past min: 15");
        Check(CelFix1214Core.Owed(3f, -1f, min, rate) == 60u, "no earlier charge (negative): from min");
        Console.WriteLine("celfix1214: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
