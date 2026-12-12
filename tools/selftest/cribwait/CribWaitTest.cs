using System;
using Ts3Fixes;

// Offline checks of CribWaitCore (cribwait, docs/703).
static class CribWaitTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // crib race: EmptyCrib(isHold, cribHasChild, fixOn, inScope)
        Check(CribWaitCore.EmptyCrib(true, false, true, true) == CribWaitCore.kEnd, "Hold walk, another Sim took the child: the walk ends (EA's Hold exits at the slot)");
        Check(CribWaitCore.EmptyCrib(true, true, true, true) == CribWaitCore.kKeep, "child still in the crib: the game's wait");
        Check(CribWaitCore.EmptyCrib(false, false, true, true) == CribWaitCore.kKeep, "not a Hold (putting a child in an empty crib): the game's wait");
        Check(CribWaitCore.EmptyCrib(true, false, false, true) == CribWaitCore.kWould, "off: would");
        Check(CribWaitCore.EmptyCrib(true, false, true, false) == CribWaitCore.kExempt, "household without cribwaithh: exempt");
        Console.WriteLine((sFail == 0 ? "ok" : "FAIL") + ": cribwait " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
