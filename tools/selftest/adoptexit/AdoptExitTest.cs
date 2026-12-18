using System;
using Ts3Fixes;

// Offline self-check of AdoptExitCore (docs/2093).
static class AdoptExitTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        Check(AdoptExitCore.Decide(true, true) == AdoptExitCore.kStop, "exit case, on: EA's branch then return");
        Check(AdoptExitCore.Decide(false, true) == AdoptExitCore.kWould, "exit case, off: would (EA's code)");
        Check(AdoptExitCore.Decide(true, false) == AdoptExitCore.kEa, "normal step, on: EA's code");
        Check(AdoptExitCore.Decide(false, false) == AdoptExitCore.kEa, "normal step, off: EA's code");
        Console.WriteLine(sFails == 0 ? "adoptexit selftest: ok" : "adoptexit selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
