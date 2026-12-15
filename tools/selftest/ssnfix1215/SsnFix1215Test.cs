using System;
using Ts3Fixes;

// Offline checks of SeasonsFix1215Core (mods/ts3fixes/src/SeasonsFix1215Core.cs, docs/2064). EA's own indexing as mutants.
static class SsnFix1215Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        float[] ea = new float[10] { 0.5f, 0.6f, 0.7f, 0.8f, 0.9f, 1f, 1f, 1f, 1f, 1f };
        // mutant (EA): reading [d] of the unshifted array gives the value for d+1, and d = 10 throws
        Check(ea[1] == 0.6f, "EA: difference 1 reads 0.6");
        bool threw = false;
        try { float x = ea[10]; if (x < 0) threw = true; } catch (IndexOutOfRangeException) { threw = true; }
        Check(threw, "EA: difference 10 throws");
        float[] s = SeasonsFix1215Core.ShiftChances(ea);
        Check(s.Length == 11, "shifted array has 11 entries");
        for (int d = 1; d <= 10; d++) Check(s[d] == ea[d - 1], "shifted[" + d + "] = orig[" + (d - 1) + "]");
        Check(s[1] == 0.5f && s[10] == 1f && s[5] == 0.9f, "difference 1 = 0.5, 5 = 0.9, 10 = 1");
        Check(ea.Length == 10 && ea[0] == 0.5f && ea[9] == 1f, "input untouched");
        Check(SeasonsFix1215Core.ShiftChances(null) == null, "null stays null");
        float[] e = new float[0];
        Check(ReferenceEquals(SeasonsFix1215Core.ShiftChances(e), e), "empty stays the same array");
        float[] one = SeasonsFix1215Core.ShiftChances(new float[1] { 0.3f });
        Check(one.Length == 2 && one[1] == 0.3f, "one entry: [0.3, 0.3]");
        // mail
        Check(!SeasonsFix1215Core.GrantResult(false, false, true), "outside the judging a failed grant stays failed (mutant: always true)");
        Check(!SeasonsFix1215Core.GrantResult(false, true, false), "switch off: EA's failed grant");
        Check(SeasonsFix1215Core.GrantResult(false, true, true), "judging + on: failed grant counts as done");
        Check(SeasonsFix1215Core.GrantResult(true, false, false) && SeasonsFix1215Core.GrantResult(true, true, true), "a successful grant stays true");
        Console.WriteLine("ssnfix1215: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
