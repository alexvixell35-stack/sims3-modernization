using System;
using Ts3Fixes;

// Offline checks of BathTwinCore (bathtwin, docs/953).
static class BathTwinTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // Decide(on, inScope, facility, human, autonomous, found)
        Check(BathTwinCore.Decide(true, true, true, true, true, true) == BathTwinCore.kGo, "turned away, free twin: go");
        Check(BathTwinCore.Decide(false, true, true, true, true, true) == BathTwinCore.kWould, "off: would");
        Check(BathTwinCore.Decide(true, false, true, true, true, true) == BathTwinCore.kExempt, "household without bathtwinhh: exempt");
        Check(BathTwinCore.Decide(true, true, true, true, false, true) == BathTwinCore.kOrder, "player's order: never redirected");
        Check(BathTwinCore.Decide(false, false, true, true, false, true) == BathTwinCore.kOrder, "player's order counted even when off");
        Check(BathTwinCore.Decide(true, true, true, true, true, false) == BathTwinCore.kNoFree, "no free twin (or only behind a locked door): EA's way");
        Check(BathTwinCore.Decide(true, true, false, true, true, true) == BathTwinCore.kNone, "not a bathroom fixture: left alone");
        Check(BathTwinCore.Decide(true, true, true, false, true, true) == BathTwinCore.kNone, "pets and horses: left alone");
        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
