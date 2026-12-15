using System;
using Ts3Fixes;

// Offline checks of CarpoolGoing1215Core (mods/ts3fixes/src/CarpoolGoing1215Core.cs, docs/2072). EA's running-interaction-only result (false) as the mutant.
static class CgwFix1215Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        Check(CarpoolGoing1215Core.HeadCounts(false, false, true, true), "outer GetInCarpool taking the Sim to work counts");
        Check(!CarpoolGoing1215Core.HeadCounts(false, false, true, false), "carpool not taking the Sim to work (plain ride): no");
        Check(!CarpoolGoing1215Core.HeadCounts(false, false, false, true), "IsTakingSimToWork without the interface is ignored");
        Check(CarpoolGoing1215Core.HeadCounts(true, false, false, false), "ICountsAsWorking counts");
        Check(CarpoolGoing1215Core.HeadCounts(false, true, false, false), "head targets the job lot counts");
        Check(!CarpoolGoing1215Core.HeadCounts(false, false, false, false), "ordinary head: no");
        Console.WriteLine("cgwfix1215: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
