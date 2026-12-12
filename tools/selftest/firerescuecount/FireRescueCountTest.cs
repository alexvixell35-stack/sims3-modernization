using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of FrcCore (firerescuecount, docs/2001).
static class FireRescueCountTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // Decide(on, recorded, freed, trapped, alive, inRoom)
        Check(FrcCore.Decide(true, true, false, true, true, false) == FrcCore.PutBack, "on: a moved, never-freed trapped Sim goes back");
        Check(FrcCore.Decide(false, true, false, true, true, false) == FrcCore.Would, "off: only counted (EA leaves it out)");
        foreach (bool on in new bool[] { false, true })
        {
            string a = on ? "on" : "off";
            Check(FrcCore.Decide(on, true, false, true, true, true) == FrcCore.None, a + ": still in its room, nothing to do");
            Check(FrcCore.Decide(on, false, false, true, true, false) == FrcCore.None, a + ": not placed by the job, never moved");
            Check(FrcCore.Decide(on, true, true, true, true, false) == FrcCore.None, a + ": freed once (EA re-trap), never moved");
            Check(FrcCore.Decide(on, true, false, false, true, false) == FrcCore.None, a + ": no longer TrappedInRoom, never moved");
            Check(FrcCore.Decide(on, true, false, true, false, false) == FrcCore.None, a + ": gone or dying, never moved");
        }

        // TakenSpot: the single key SetupTask removed
        List<string> before = new List<string> { "a", "b", "c" };
        Check(FrcCore.TakenSpot(before, new List<string> { "a", "c" }) == 1, "middle key taken");
        Check(FrcCore.TakenSpot(before, new List<string> { "b", "c" }) == 0, "first key taken");
        Check(FrcCore.TakenSpot(before, new List<string> { "a", "b" }) == 2, "last key taken");
        Check(FrcCore.TakenSpot(before, new List<string> { "a", "b", "c" }) == -1, "nothing taken");
        Check(FrcCore.TakenSpot(before, new List<string> { "a" }) == -1, "two taken: not ours to guess");
        Check(FrcCore.TakenSpot(before, new List<string> { "a", "x" }) == -1, "one taken and one added: not ours to guess");
        Check(FrcCore.TakenSpot(before, new List<string> { "a", "b", "x" }) == -1, "one gone, one new, same size: not a SetupTask removal");
        Check(FrcCore.TakenSpot(new List<string>(), new List<string>()) == -1, "empty list");
        Check(FrcCore.TakenSpot<string>(null, new List<string>()) == -1, "no before list");
        Check(FrcCore.TakenSpot(before, null) == -1, "no after list");

        // ProbeVerdict(inTrapRoom, putBack)
        Check(FrcCore.ProbeVerdict(false, false) == "BROKEN", "out of its room: the bug");
        Check(FrcCore.ProbeVerdict(false, true) == "BROKEN", "put back but out again: still the bug");
        Check(FrcCore.ProbeVerdict(true, true) == "FIXED", "back in its room by the hook");
        Check(FrcCore.ProbeVerdict(true, false) == "NOT-REPRODUCED", "EA's reset left it in");

        Console.WriteLine("firerescuecount selftest: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
