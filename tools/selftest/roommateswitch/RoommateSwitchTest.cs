using System;
using Ts3Fixes;

// Offline checks of RswCore (roommateswitch, docs/2131).
static class RoommateSwitchTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // Decide(on, hh, listed, inActive, inOther)
        Check(RswCore.Decide(true, true, 2, 0, 2) == RswCore.Pause, "both on: all roommates live with another household, paused");
        Check(RswCore.Decide(true, true, 3, 0, 1) == RswCore.Pause, "both on: one found elsewhere, two unresolved, paused");
        Check(RswCore.Decide(true, false, 2, 0, 2) == RswCore.Would, "base only: counted, EA runs");
        Check(RswCore.Decide(false, true, 2, 0, 2) == RswCore.Would, "hh only: counted, EA runs");
        Check(RswCore.Decide(false, false, 2, 0, 2) == RswCore.Would, "off: counted, EA runs");
        foreach (bool on in new bool[] { false, true })
            foreach (bool hh in new bool[] { false, true })
            {
                string a = (on ? "on" : "off") + "/" + (hh ? "hh" : "-");
                Check(RswCore.Decide(on, hh, 0, 0, 0) == RswCore.Ea, a + ": empty list (fresh service of the active household), EA");
                Check(RswCore.Decide(on, hh, 2, 2, 0) == RswCore.Ea, a + ": the active household's own roommates, EA");
                Check(RswCore.Decide(on, hh, 3, 1, 2) == RswCore.Ea, a + ": one roommate lives with the active household, EA");
                Check(RswCore.Decide(on, hh, 2, 0, 0) == RswCore.Ea, a + ": only unresolved ids, EA (core build's kick patch)");
                Check(RswCore.Decide(on, hh, -1, 0, 1) == RswCore.Ea, a + ": bad count, EA");
            }
        Console.WriteLine("roommateswitch: " + (sRun - sFail) + "/" + sRun + " checks pass");
        return sFail == 0 ? 0 : 1;
    }
}
