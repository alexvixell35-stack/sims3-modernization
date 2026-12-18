using System;
using Ts3Fixes;

// Offline self-check of OccultOffWorldCore (docs/2094).
static class OccultOffWorldTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        const int None = OccultOffWorldCore.kNone, Fix = OccultOffWorldCore.kFix, Would = OccultOffWorldCore.kWould;
        // Decide(on, offWorld, leftover)
        Check(OccultOffWorldCore.Decide(true, false, true) == None, "instantiated: EA's body did the cleanup");
        Check(OccultOffWorldCore.Decide(false, false, true) == None, "instantiated, off: nothing counted");
        Check(OccultOffWorldCore.Decide(true, true, false) == None, "off-world, nothing left behind");
        Check(OccultOffWorldCore.Decide(true, true, true) == Fix, "off-world, trait left: fix");
        Check(OccultOffWorldCore.Decide(false, true, true) == Would, "off-world, switch off: would");

        // FoodToRestore(current, vampireFood, previous)
        Check(OccultOffWorldCore.FoodToRestore(7, 7, 3) == 3, "plasma food -> previous");
        Check(OccultOffWorldCore.FoodToRestore(7, 7, 0) == 0, "previous None kept as EA does");
        Check(OccultOffWorldCore.FoodToRestore(5, 7, 3) == -1, "player changed food: kept");

        Console.WriteLine(sFails == 0 ? "occultoffworld selftest: ok" : "occultoffworld selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
