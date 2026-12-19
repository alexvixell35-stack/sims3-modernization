using System;
using Ts3Fixes;

// Offline checks of MirCore (moveinrejectonce, docs/2166).
static class MoveInRejectOnceTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // Decide(on, hh, sameSim, sameTick)
        Check(MirCore.Decide(true, true, true, true) == MirCore.Skip, "both on: EA's repeat call (same Sim, same tick) skipped");
        Check(MirCore.Decide(true, false, true, true) == MirCore.Would, "base only: counted, EA runs");
        Check(MirCore.Decide(false, true, true, true) == MirCore.Would, "hh only: counted, EA runs");
        Check(MirCore.Decide(false, false, true, true) == MirCore.Would, "off: counted, EA runs");
        foreach (bool on in new bool[] { false, true })
            foreach (bool hh in new bool[] { false, true })
            {
                string a = (on ? "on" : "off") + "/" + (hh ? "hh" : "-");
                Check(MirCore.Decide(on, hh, false, false) == MirCore.Ea, a + ": first rejection, EA");
                Check(MirCore.Decide(on, hh, true, false) == MirCore.Ea, a + ": same NPC asking again later, EA");
                Check(MirCore.Decide(on, hh, false, true) == MirCore.Ea, a + ": another NPC in the same tick, EA");
            }
        Console.WriteLine("moveinrejectonce: " + (sRun - sFail) + "/" + sRun + " checks pass");
        return sFail == 0 ? 0 : 1;
    }
}
