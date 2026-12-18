using System;
using Ts3Fixes;

// Offline checks of HjcCore (horsejumpcb, docs/2089).
static class HorseJumpCbTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        foreach (bool on in new bool[] { false, true })
            Check(HjcCore.Decide(on, false, 0) == HjcCore.Ea, (on ? "on" : "off") + ": no held callback, no missing jump: EA's Cleanup alone");
        Check(HjcCore.Decide(true, true, 0) == HjcCore.Act, "on: a held callback is removed first");
        Check(HjcCore.Decide(true, false, 2) == HjcCore.Act, "on: missing jumps are dropped");
        Check(HjcCore.Decide(true, true, 1) == HjcCore.Act, "on: both");
        Check(HjcCore.Decide(false, true, 0) == HjcCore.Would, "off: a held callback is only counted");
        Check(HjcCore.Decide(false, false, 1) == HjcCore.Would, "off: a missing jump is only counted");
        Console.WriteLine("horsejumpcb: " + (sRun - sFail) + "/" + sRun + " checks passed");
        return sFail == 0 ? 0 : 1;
    }
}
