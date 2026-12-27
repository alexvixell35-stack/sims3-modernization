using System;
using Ts3Fixes;

// Offline checks of Sib3Fix1205Core (docs/926): the alarm fixes remove only when on and the handle is set.
static class Sib3Fix1205Test
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        Check(Sib3Fix1205Core.RemoveRight(true, true), "alarms on, handle set: removed through the right manager");
        Check(!Sib3Fix1205Core.RemoveRight(true, false), "alarms on, no handle: nothing to remove");
        Check(!Sib3Fix1205Core.RemoveRight(false, true), "alarms off: EA's no-op kept");

        Console.WriteLine("sib3fix1205: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
