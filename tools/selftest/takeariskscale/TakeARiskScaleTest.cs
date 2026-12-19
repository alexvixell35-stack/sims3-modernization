using System;
using Ts3Fixes;

// Offline checks of TakeARiskScaleCore (mods/ts3fixes/src/TakeARiskScaleCore.cs, docs/2220). Shipped tuning:
// kChanceRiskOutcome1..4 = 0.1 / 0.3 / 0.4 / 0.2 ("Range:0-1f"); EA draws RandomUtil.GetFloat(1, 100).
static class TakeARiskScaleTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int[] Mix(float k)
    {
        int[] n = new int[5];
        for (int i = 0; i < 9901; i++)  // an even sweep of EA's 1-100 draw
        {
            float d = 1f + i * 0.01f;
            n[TakeARiskScaleCore.Outcome(d, 0.1f * k, 0.3f * k, 0.4f * k)]++;
        }
        return n;
    }

    static int Main()
    {
        // EA's shipped tuning: only outcome 4 ever runs; scaled, 10 / 30 / 40 / 20 %
        float k = TakeARiskScaleCore.Scale(0.1f, 0.3f, 0.4f, 0.2f);
        Check(k == 100f, "shipped 0-1 tuning scales by 100");
        int[] ea = Mix(1f);
        Check(ea[4] == 9901 && ea[1] + ea[2] + ea[3] == 0, "EA: every draw is outcome 4");
        int[] fx = Mix(k);
        Check(fx[1] == 900, "scaled: outcome 1 = draws 1-9.99 (~9 %), got " + fx[1]);
        Check(Math.Abs(fx[2] - 3000) <= 2, "scaled: outcome 2 30 %, got " + fx[2]);
        Check(Math.Abs(fx[3] - 4000) <= 2, "scaled: outcome 3 40 %, got " + fx[3]);
        Check(fx[4] == 2001, "scaled: outcome 4 = draws 80-100 (~20 %), got " + fx[4]);
        // percent tuning (a mod already fixed the scale) or odd values: EA's comparison unchanged
        Check(TakeARiskScaleCore.Scale(10f, 30f, 40f, 20f) == 1f, "percent tuning left alone");
        Check(TakeARiskScaleCore.Scale(0.5f, 0.5f, 0.5f, 0.5f) == 1f, "chances summing over 1 left alone");
        Check(TakeARiskScaleCore.Scale(0f, 0f, 0f, 0f) == 1f, "all zero left alone");
        Check(TakeARiskScaleCore.Scale(float.NaN, 0.3f, 0.4f, 0.2f) == 1f, "NaN left alone");
        Check(TakeARiskScaleCore.Scale(-0.1f, 0.3f, 0.4f, 0.2f) == 1f, "negative left alone");
        Check(TakeARiskScaleCore.Scale(0.25f, 0.25f, 0.25f, 0.25f) == 100f, "other 0-1 tuning summing to 1 scales");
        // outcome boundaries (EA's < comparisons)
        Check(TakeARiskScaleCore.Outcome(9.99f, 10f, 30f, 40f) == 1, "below o1 -> 1");
        Check(TakeARiskScaleCore.Outcome(10f, 10f, 30f, 40f) == 2, "at o1 -> 2");
        Check(TakeARiskScaleCore.Outcome(40f, 10f, 30f, 40f) == 3, "at o1+o2 -> 3");
        Check(TakeARiskScaleCore.Outcome(80f, 10f, 30f, 40f) == 4, "at o1+o2+o3 -> 4");
        // scope
        Check(TakeARiskScaleCore.Want(false, true, false), "townie career under the base switch");
        Check(!TakeARiskScaleCore.Want(true, true, false), "household career not under the base switch");
        Check(TakeARiskScaleCore.Want(true, false, true), "household career under the hh switch");
        Check(!TakeARiskScaleCore.Want(false, false, true), "townie career not under the hh switch");
        Console.WriteLine((sFail == 0 ? "OK " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
