using System;
using Ts3Fixes;

// Offline checks of DescWealthNoticeCore (mods/ts3fixes/src/DescWealthNoticeCore.cs, docs/2140).
static class DescWealthNoticeTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // funds 5,000, home lot worth 60,000 more, properties 1,000
        Check(DescWealthNoticeCore.Worth(false, 5000, 65000, 1000) == 6000, "EA tunable off: family funds + properties (CalculateHouseholdScores)");
        Check(DescWealthNoticeCore.Worth(true, 5000, 65000, 1000) == 66000, "EA tunable on: total worth + properties");
        Check(DescWealthNoticeCore.Worth(false, 5000, 65000, 1000) != 65000 + 1000, "mutant (EA OnFundsChanged): total worth is not the descendants' measure");
        Check(DescWealthNoticeCore.BandMoved(1, 2) && !DescWealthNoticeCore.BandMoved(2, 2), "notice only when the band moved");
        Console.WriteLine("descwealthnotice: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
