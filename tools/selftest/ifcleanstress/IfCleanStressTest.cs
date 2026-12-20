using System;
using Ts3Fixes;

// Offline checks of IfCleanStressCore (mods/ts3fixes/src/IfCleanStressCore.cs, docs/2265).
static class IfCleanStressTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        Check(IfCleanStressCore.CheckStress(true, true), "on, chained run: EA's stress exit is checked");
        Check(!IfCleanStressCore.CheckStress(true, false), "on, first run from the social: runs as EA");
        Check(!IfCleanStressCore.CheckStress(false, true), "off: never checked");
        Check(!IfCleanStressCore.CheckStress(false, false), "off, first run: never checked");
        Check(IfCleanStressCore.Outcome(true, true, true) == 1, "on, chained, stressed: stopped");
        Check(IfCleanStressCore.Outcome(false, true, true) == 2, "off, chained, stressed: would stop");
        Check(IfCleanStressCore.Outcome(true, true, false) == 0, "not stressed: EA's run");
        Check(IfCleanStressCore.Outcome(true, false, true) == 0, "first run stressed: EA's run");
        Check(IfCleanStressCore.Outcome(false, false, true) == 0, "off, first run stressed: not counted");
        Console.WriteLine("ifcleanstress: " + (sRun - sFail) + "/" + sRun + " checks pass");
        return sFail == 0 ? 0 : 1;
    }
}
