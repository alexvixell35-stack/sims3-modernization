using System;
using Ts3Fixes;

// Offline checks of ShowFix1215Core (mods/ts3fixes/src/ShowFix1215Core.cs, docs/2063). EA's own behaviour as the mutant.
static class ShwFix1215Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        Check(ShowFix1215Core.Timeout(false, false) == 0, "switch off: EA's body even for a dropped gig (mutant: EA)");
        Check(ShowFix1215Core.Timeout(true, false) == 1, "dropped gig: Cleanup only, no missed-job event");
        Check(ShowFix1215Core.Timeout(true, true) == 0, "a live gig keeps EA's body");
        Check(ShowFix1215Core.Timeout(false, true) == 0, "off and live: EA's body");
        Console.WriteLine("shwfix1215: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
