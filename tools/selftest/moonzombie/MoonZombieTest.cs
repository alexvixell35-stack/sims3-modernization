using System;
using Ts3Fixes;

// Offline checks of MzCore (moonzombie, docs/2087).
static class MoonZombieTest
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
        {
            string a = on ? "on" : "off";
            Check(MzCore.Pick(on, false) == MzCore.Ea, a + ": a Sim that is not a zombie goes through EA's IsZombifiable");
            Check(MzCore.Start(on, false) == MzCore.Ea, a + ": a Sim with no Zombie buff rises the EA way");
            Check(MzCore.AfterRun(on, true) == MzCore.Ea, a + ": a revealed zombie keeps EA's state");
        }
        Check(MzCore.Pick(true, true) == MzCore.Act, "on: an already-zombie Sim is refused, as TriggerLunarEvents does");
        Check(MzCore.Pick(false, true) == MzCore.Would, "off: an already-zombie pick is only counted");
        Check(MzCore.Start(true, true) == MzCore.Act, "on: no rise for a Sim that already has the buff (the re-add never ends the wait)");
        Check(MzCore.Start(false, true) == MzCore.Would, "off: EA rises it (counted)");
        Check(MzCore.AfterRun(true, false) == MzCore.Act, "on: a Sim whose reveal never ran is made visible");
        Check(MzCore.AfterRun(false, false) == MzCore.Would, "off: left as EA leaves it (counted)");
        Console.WriteLine("moonzombie: " + (sRun - sFail) + "/" + sRun + " checks passed");
        return sFail == 0 ? 0 : 1;
    }
}
