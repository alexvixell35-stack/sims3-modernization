using System;
using Ts3Fixes;

// Offline self-check of SprayTanResultCore (docs/1027).
static class SprayTanResultTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        Check(SprayTanResultCore.Decide(true, true) == SprayTanResultCore.kSkip, "on, no tan applied: skip the notice");
        Check(SprayTanResultCore.Decide(false, true) == SprayTanResultCore.kWould, "off, no tan applied: would (EA's body)");
        Check(SprayTanResultCore.Decide(true, false) == SprayTanResultCore.kEa, "on, tan applied: EA's result");
        Check(SprayTanResultCore.Decide(false, false) == SprayTanResultCore.kEa, "off, tan applied: EA's result");
        Console.WriteLine(sFails == 0 ? "spraytanresult selftest: ok" : "spraytanresult selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
