using System;
using Ts3Fixes;

// Offline checks of SeasonsFix1215Core (mods/ts3fixes/src/SeasonsFix1215Core.cs, docs/2064). EA's own behaviour as mutant.
static class SsnFix1215Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        Check(!SeasonsFix1215Core.GrantResult(false, false, true), "outside the judging a failed grant stays failed (mutant: always true)");
        Check(!SeasonsFix1215Core.GrantResult(false, true, false), "switch off: EA's failed grant");
        Check(SeasonsFix1215Core.GrantResult(false, true, true), "judging + on: failed grant counts as done");
        Check(SeasonsFix1215Core.GrantResult(true, false, false) && SeasonsFix1215Core.GrantResult(true, true, true), "a successful grant stays true");
        Console.WriteLine("ssnfix1215: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
