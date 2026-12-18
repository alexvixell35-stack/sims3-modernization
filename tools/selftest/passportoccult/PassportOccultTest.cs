using System;
using Ts3Fixes;

// Offline self-check of PassportOccultCore (docs/2096).
static class PassportOccultTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        const int Ea = PassportOccultCore.kEa, Skip = PassportOccultCore.kSkip, Would = PassportOccultCore.kWould;
        Check(PassportOccultCore.Decide(true, true, true, true) == Skip, "EA's re-add of a held type: skipped");
        Check(PassportOccultCore.Decide(false, true, true, true) == Would, "off: EA, counted");
        Check(PassportOccultCore.Decide(true, false, true, true) == Ea, "outside the passport return: EA");
        Check(PassportOccultCore.Decide(true, true, false, true) == Ea, "passport AddOccult reward (not a restore): EA");
        Check(PassportOccultCore.Decide(true, true, true, false) == Ea, "restore of an empty list while instantiating: EA");
        Check(PassportOccultCore.Decide(false, false, false, false) == Ea, "nothing: EA");
        Console.WriteLine(sFails == 0 ? "passportoccult selftest: ok" : "passportoccult selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
