using System;
using Ts3Fixes;

// Offline checks of BoatGoneCore (boatgone, docs/974 §2).
static class BoatGoneTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // bug case (2026-12-02 / 2026-12-04: NPC driver seated in a destroyed BoatSpeedBoat): freed and reset
        Check(BoatGoneCore.Decide(true, true, true, false, false) == BoatGoneCore.kFree, "NPC seated in a destroyed boat: freed");
        Check(BoatGoneCore.Decide(true, false, true, false, false) == BoatGoneCore.kNone, "live boat without RoutingComponent: boatroutenull's case");
        Check(BoatGoneCore.Decide(false, true, true, false, false) == BoatGoneCore.kNone, "not seated in that boat: not touched");
        Check(BoatGoneCore.Decide(true, true, false, false, false) == BoatGoneCore.kWould, "off: would");
        Check(BoatGoneCore.Decide(true, true, false, true, true) == BoatGoneCore.kWould, "off wins over hh");
        Check(BoatGoneCore.Decide(true, true, true, true, false) == BoatGoneCore.kExempt, "household without boatgonehh: exempt");
        Check(BoatGoneCore.Decide(true, true, true, true, true) == BoatGoneCore.kFree, "household with boatgonehh: freed");
        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
