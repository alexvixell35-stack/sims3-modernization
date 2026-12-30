using System;
using Ts3Fixes;

// Offline checks of MathScanCore (mods/ts3fixes/src/MathScan.cs, docs/2028). The mutant rows are EA's own rolls with the
// shipped tuning values (GameplayData.package): each one must give the broken number the fix is there to change.
static class MathScanTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static bool Near(float a, float b) { return a - b < 0.0001f && b - a < 0.0001f; }

    static float Clamp01(float p) { return p < 0f ? 0f : p > 1f ? 1f : p; }

    // EA's rolls as probabilities: RandomChance is GetFloat(0, 100) < c, RandomChance01 is GetFloat(0, 1) < c.
    static float EaRandomChance(float c) { return Clamp01(c / 100f); }
    static float EaRandomChance01(float c) { return Clamp01(c); }

    // EA's MathHelpers.LinearInterpolate (held at both ends), the first half of InterpolatedChance.
    static float EaLerp(float minR, float maxR, float minV, float maxV, float x)
    {
        if (x < minR) return minV;
        if (x > maxR || minR == maxR) return maxV;
        return minV + (x - minR) / (maxR - minR) * (maxV - minV);
    }

    // Share of the draws that land on `index` with EA's GetWeightedIndex over `weights`.
    static float Share(float[] weights, int index)
    {
        float sum = 0f;
        foreach (float w in weights) sum += w;
        return index < weights.Length ? weights[index] / sum : 0f;
    }

    static int Main()
    {
        // household gate
        Check(MathScanCore.Applies(true, false, false) && MathScanCore.Applies(true, true, false), "base switch: non-household Sims");
        Check(!MathScanCore.Applies(true, false, true), "base switch alone: not a household Sim");
        Check(MathScanCore.Applies(true, true, true), "both switches: household Sims too");
        Check(!MathScanCore.Applies(false, true, true) && !MathScanCore.Applies(false, true, false), "hh switch alone does nothing");

        // Percent: a 0-1 chance for a 0-100 roll
        Check(Near(MathScanCore.Percent(0.2f), 20f) && Near(MathScanCore.Percent(0.6f), 60f), "consign shipped 0.2 / 0.6: 20 / 60");
        Check(Near(MathScanCore.Percent(0.3f), 30f) && Near(MathScanCore.Percent(0.7f), 70f), "Born Salesman shipped 0.3 / 0.7: 30 / 70");
        Check(Near(MathScanCore.Percent(0.05f), 5f), "consign code default 0.05: 5");
        Check(Near(MathScanCore.Percent(0.1f), 10f), "heckle shipped 0.1: 10");
        Check(Near(MathScanCore.Percent(1f), 100f), "1 is 100%");
        Check(MathScanCore.Percent(5f) == 5f && MathScanCore.Percent(60f) == 60f, "above 1: a percent already, left alone");
        Check(MathScanCore.Percent(0f) == 0f && MathScanCore.Percent(-1f) == -1f, "0 and negative: left alone");
        Check(MathScanCore.Percent(-0.5f) == -0.5f, "negative: left alone");
        Check(float.IsNaN(MathScanCore.Percent(float.NaN)), "NaN: left alone");

        // Fraction: a 0-100 chance for a 0-1 roll
        Check(Near(MathScanCore.Fraction(75f), 0.75f) && Near(MathScanCore.Fraction(50f), 0.5f), "balloon shipped 75 / code 50: 0.75 / 0.5");
        Check(Near(MathScanCore.Fraction(100f), 1f), "100 is 1");
        Check(MathScanCore.Fraction(0.75f) == 0.75f && MathScanCore.Fraction(1f) == 1f && MathScanCore.Fraction(0f) == 0f, "1 or less: a fraction already");
        Check(MathScanCore.Fraction(150f) == 150f && float.IsNaN(MathScanCore.Fraction(float.NaN)), "above 100 and NaN: left alone");

        // 1. consignfeedbackscale: EA's InterpolatedChance over quality [threshold, 1]
        Check(Near(EaRandomChance(EaLerp(0.6f, 1f, 0.2f, 0.6f, 1f)), 0.006f), "mutant (EA): perfect quality, 0.6% positive feedback");
        Check(Near(EaRandomChance(EaLerp(0.6f, 1f, 0.2f, 0.6f, 0.6f)), 0.002f), "mutant (EA): threshold quality, 0.2%");
        Check(Near(EaRandomChance(EaLerp(0.6f, 1f, MathScanCore.Percent(0.2f), MathScanCore.Percent(0.6f), 1f)), 0.6f), "fix: perfect quality, 60%");
        Check(Near(EaRandomChance(EaLerp(0.6f, 1f, MathScanCore.Percent(0.2f), MathScanCore.Percent(0.6f), 0.8f)), 0.4f), "fix: quality 0.8, 40%");
        Check(Near(EaRandomChance(EaLerp(0.5f, 1f, 0.3f, 0.7f, 0.5f)), 0.003f), "mutant (EA): Born Salesman at threshold, 0.3%");
        Check(Near(EaRandomChance(EaLerp(0.5f, 1f, MathScanCore.Percent(0.3f), MathScanCore.Percent(0.7f), 1f)), 0.7f), "fix: Born Salesman perfect quality, 70%");

        // 2. hecklefailscale: shipped SingerCareer.kChanceToFail 25, BoxOfDanger.kChanceToEpicFail 3, heckle 0.1
        Check(Near(EaRandomChance(25f + 0.1f), 0.251f), "mutant (EA): heckled Sing-a-Gram fails 25.1%");
        Check(Near(EaRandomChance(25f + MathScanCore.Percent(0.1f)), 0.35f), "fix: heckled Sing-a-Gram fails 35%");
        Check(Near(EaRandomChance(3f + 0.1f), 0.031f) && Near(EaRandomChance(3f + MathScanCore.Percent(0.1f)), 0.13f), "Box of Danger epic fail: EA 3.1%, fix 13%");
        Check(Near(EaRandomChance01(0.3f + 0.1f) - EaRandomChance01(0.3f), MathScanCore.Percent(0.1f) / 100f), "the fix adds what FrontStageKit's 0-1 roll adds (10 points)");
        Check((int)(0.1f * 100f) == 10 && Near(MathScanCore.Percent(0.1f), 10f), "the fix adds what BalancingBall adds ((int)(x * 100))");

        // 3. ufogemweights: shipped gem weights (10) and metal weights (5)
        float[] gem = { 5f, 5f, 7f, 7f, 10f, 20f, 20f, 5f, 20f, 1f };
        float[] metal = { 4f, 15f, 35f, 45f, 1f };
        Check(MathScanCore.GemPickUsable(10, gem), "shipped gem weights: usable");
        Check(!MathScanCore.GemPickUsable(10, metal), "mutant (EA): the metal weights do not fit the gem list");
        Check(Near(Share(metal, 6), 0f) && Near(Share(gem, 6), 0.2f), "Diamond (slot 6): EA 0%, fix 20%");
        Check(Near(Share(metal, 4), 0.01f) && Near(Share(gem, 4), 0.1f), "Yellow (slot 4): EA 1%, fix 10%");
        Check(Near(Share(metal, 3), 0.45f) && Near(Share(gem, 3), 0.07f), "Ruby (slot 3): EA 45%, fix 7%");
        Check(!MathScanCore.GemPickUsable(10, new float[10]), "all zero: EA's pick returns slot 0, not used");
        Check(!MathScanCore.GemPickUsable(0, new float[0]) && !MathScanCore.GemPickUsable(10, null), "empty or missing: not used");
        Check(!MathScanCore.GemPickUsable(2, new float[] { 1f, float.NaN }) && !MathScanCore.GemPickUsable(2, new float[] { 2f, -1f }), "NaN or negative weight: not used");
        Check(!MathScanCore.GemPickUsable(2, new float[] { float.MaxValue, float.MaxValue }), "infinite sum: not used");

        // 4. horsethoughtballoon: shipped kThoughtBalloonChance 75
        Check(EaRandomChance01(75f) == 1f, "mutant (EA): RandomChance01(75) is always true");
        Check(Near(EaRandomChance01(MathScanCore.Fraction(75f)), 0.75f), "fix: 75%");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
