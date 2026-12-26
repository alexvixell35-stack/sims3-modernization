using System;
using Ts3Fixes;

// Offline checks of FirewalkSkillCore (mods/ts3fixes/src/FirewalkSkillCore.cs, docs/2118). Shipped tuning (FirewalkPit):
// kOutcomeWeightsModAtMinSkillLevel 4, 3, 2, 1; kOutcomeWeightsModAtMaxSkillLevel 1, 2, 3, 4 (Totally Fail .. Totally Succeed).
static class FirewalkSkillTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }
    static bool Eq(float[] a, params float[] b)
    {
        if (a == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (Math.Abs(a[i] - b[i]) > 1e-3) return false;
        return true;
    }

    static int Main()
    {
        float[] lo = { 4f, 3f, 2f, 1f }, hi = { 1f, 2f, 3f, 4f };
        // EA's call as shipped, max level 2: nothing at level 0 and 1, 0.67 on the last outcome at level 2
        Check(Eq(FirewalkSkillCore.EaWeights(lo, hi, 2, 0), 0f, 0f, 0f, 0f), "EA level 0: all 0");
        Check(Eq(FirewalkSkillCore.EaWeights(lo, hi, 2, 1), 0f, 0f, 0f, 0f), "EA level 1: all 0");
        Check(Eq(FirewalkSkillCore.EaWeights(lo, hi, 2, 2), 0f, 0f, 0f, 0.6667f), "EA level 2: 0, 0, 0, 0.67");
        // the tuning comment: from the min-skill row to the max-skill row
        Check(Eq(FirewalkSkillCore.Weights(lo, hi, 2, 0), 4f, 3f, 2f, 1f), "level 0: the min-skill row");
        Check(Eq(FirewalkSkillCore.Weights(lo, hi, 2, 1), 2.5f, 2.5f, 2.5f, 2.5f), "level 1: halfway");
        Check(Eq(FirewalkSkillCore.Weights(lo, hi, 2, 2), 1f, 2f, 3f, 4f), "level 2: the max-skill row");
        Check(Eq(FirewalkSkillCore.Weights(lo, hi, 10, 5), 2.5f, 2.5f, 2.5f, 2.5f), "another max level: halfway at 5 of 10");
        Check(Eq(FirewalkSkillCore.Weights(lo, hi, 2, -1), 4f, 3f, 2f, 1f), "a skill not learned yet (-1): the min-skill row");
        Check(Eq(FirewalkSkillCore.Weights(lo, hi, 2, 3), 1f, 2f, 3f, 4f), "above the max level: the max-skill row");
        Check(FirewalkSkillCore.Weights(null, hi, 2, 1) == null && FirewalkSkillCore.Weights(lo, new float[2], 2, 1) == null, "a missing or short row: no answer (EA's result stays)");
        Check(FirewalkSkillCore.Lerp(0f, 10f, 100f, 200f, 5f) == 150f && FirewalkSkillCore.Lerp(0f, 10f, 100f, 200f, -1f) == 100f && FirewalkSkillCore.Lerp(0f, 10f, 100f, 200f, 11f) == 200f, "Lerp as EA's LinearInterpolate");
        Check(FirewalkSkillCore.Same(new float[] { 1f, 2f }, new float[] { 1f, 2f }) && !FirewalkSkillCore.Same(new float[] { 1f, 2f }, new float[] { 1f, 3f }) && !FirewalkSkillCore.Same(null, new float[1]), "Same");
        Check(!FirewalkSkillCore.Same(FirewalkSkillCore.EaWeights(lo, hi, 2, 0), FirewalkSkillCore.Weights(lo, hi, 2, 0)), "the case shows at level 0 with the shipped rows");
        Console.WriteLine("firewalkskill selftest: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
