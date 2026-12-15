using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of UniFix1215Core (mods/ts3fixes/src/UniFix1215Core.cs, docs/2055). EA's own formulas as mutants.
static class UniFix1215Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    // EA's RenewSholarship probation part (after the D check), as written
    static bool EaProbation(bool onProbation, int credits, float grade)
    {
        if (credits <= 0 || grade < 60f) return !onProbation;  // first bad term sets it, second loses the aid (flag cleared with it)
        return onProbation;                                    // a passing term never clears it
    }

    static int Main()
    {
        Check(EaProbation(true, 12, 0.9f * 100f), "mutant (EA): a passing term leaves the probation flag set");
        Check(UniFix1215Core.ClearProbation(true, 12, 90f, 60f), "fix: passing term clears it");
        Check(UniFix1215Core.ClearProbation(true, 12, 60f, 60f), "fix: exactly C passes");
        Check(!UniFix1215Core.ClearProbation(true, 12, 59.9f, 60f), "fix: under C keeps it");
        Check(!UniFix1215Core.ClearProbation(true, 0, 90f, 60f), "fix: no credits keeps it");
        Check(!UniFix1215Core.ClearProbation(false, 12, 90f, 60f), "fix: aid already lost, nothing to clear");

        // EA: one shared last time. Two students update 60 minutes after Begin: A gets 60, B gets 0 (mutant).
        long shared = 0, now = 60;
        long aGain = now - shared; shared = now;
        long bGain = now - shared; shared = now;
        Check(aGain == 60 && bGain == 0, "mutant (EA): the second student gets nothing");
        // fix: one stored time per instance
        object a = new object(), b = new object();
        Dictionary<object, long> m = new Dictionary<object, long>();
        m[a] = 0; m[b] = 0; shared = 0;
        long ga = now - UniFix1215Core.LastFor(m, a, shared); m[a] = now; shared = now;
        long gb = now - UniFix1215Core.LastFor(m, b, shared); m[b] = now; shared = now;
        Check(ga == 60 && gb == 60, "fix: both students get 60");
        Check(UniFix1215Core.LastFor(m, new object(), 7) == 7 && UniFix1215Core.LastFor(m, null, 9) == 9, "no stored time: EA's shared value");
        Console.WriteLine("unifix1215: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
