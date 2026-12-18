using System;
using Ts3Fixes;

// Offline checks of Og2Core (mummyjarcount / plumbotlistenerdup, docs/2098).
static class OccultGuards2Test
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
            for (int n = 0; n <= 5; n++) Check(Og2Core.Jars(on, n) == Og2Core.Ea, a + ": " + n + " jars go through EA");
            Check(Og2Core.Extra(on, false, false, true) == Og2Core.Ea, a + ": another object's listener is never touched");
            Check(Og2Core.Extra(on, true, true, true) == Og2Core.Ea, a + ": the robot's own field listener stays");
            Check(Og2Core.Extra(on, true, false, false) == Og2Core.Ea, a + ": nothing is removed while the field's listener is not registered");
        }
        Check(Og2Core.Jars(true, 6) == Og2Core.Act && Og2Core.Jars(true, 12) == Og2Core.Act, "on: six or more jars are cut");
        Check(Og2Core.Jars(false, 6) == Og2Core.Would, "off: only counted");
        Check(Og2Core.Keep(4) == 4 && Og2Core.Keep(5) == 5 && Og2Core.Keep(9) == 5, "the list keeps at most five");
        Check(Og2Core.MarkInUse(true, 5), "five jars for the summon are marked in use, as EA marks them");
        Check(!Og2Core.MarkInUse(true, 4), "four jars are not marked (EA marks only at five)");
        Check(!Og2Core.MarkInUse(false, 5), "the availability test marks nothing");
        Check(Og2Core.Extra(true, true, false, true) == Og2Core.Act, "on: an extra listener or handler of this robot is removed");
        Check(Og2Core.Extra(false, true, false, true) == Og2Core.Would, "off: only counted");
        Console.WriteLine("occultguards2: " + (sRun - sFail) + "/" + sRun + " checks passed");
        return sFail == 0 ? 0 : 1;
    }
}
