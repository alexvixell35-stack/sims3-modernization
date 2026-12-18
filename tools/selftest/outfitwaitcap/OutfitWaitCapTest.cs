using System;
using Ts3Fixes;

// Offline checks of OwcCore (outfitwaitcap, docs/2088).
static class OutfitWaitCapTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        float capS = OwcCore.CapSimMinutes; int capR = OwcCore.CapRealMs;
        foreach (bool on in new bool[] { false, true })
        {
            string a = on ? "on" : "off";
            Check(OwcCore.Decide(on, true, capS * 10, capR * 10, false) == OwcCore.Wait, a + ": a ready outfit is EA's (StageComplete already set)");
            Check(OwcCore.Decide(on, false, 0f, 0, false) == OwcCore.Wait, a + ": a fresh wait waits");
            Check(OwcCore.Decide(on, false, capS - 1f, capR * 10, false) == OwcCore.Wait, a + ": real time over, sim time under: waits (paused or slow game)");
            Check(OwcCore.Decide(on, false, capS * 10, capR - 1, false) == OwcCore.Wait, a + ": sim time over, real time under: waits (top speed, the build is still running)");
        }
        Check(OwcCore.Decide(true, false, capS, capR, false) == OwcCore.Cut, "on: both clocks at the cap: cut");
        Check(OwcCore.Decide(true, false, capS * 5, capR * 5, true) == OwcCore.Cut, "on: cut even after an off-count");
        Check(OwcCore.Decide(false, false, capS, capR, false) == OwcCore.Would, "off: counted once");
        Check(OwcCore.Decide(false, false, capS * 5, capR * 5, true) == OwcCore.Wait, "off: not counted twice");
        Check(capS >= 30f && capR >= 10000, "the cap is far above a working outfit build");
        Console.WriteLine("outfitwaitcap: " + (sRun - sFail) + "/" + sRun + " checks passed");
        return sFail == 0 ? 0 : 1;
    }
}
