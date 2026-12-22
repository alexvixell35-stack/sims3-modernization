using System;
using Ts3Fixes;

// Offline checks of SitPartRepairCore (mods/ts3fixes/src/SitPartRepairCore.cs, docs/2120). A bathtub has 2 sit parts
// (a ShowerTub its own), a sittable fountain 6.
static class SitPartRepairTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        Check(SitPartRepairCore.NeedsRepair(true, true, 0), "a component with an empty list is EA's case");
        Check(!SitPartRepairCore.NeedsRepair(true, true, 2), "a list with parts is left alone");
        Check(!SitPartRepairCore.NeedsRepair(true, true, 1), "a partly filled list is left alone (EA repairs only Count == 0)");
        Check(!SitPartRepairCore.NeedsRepair(false, false, 0), "no sittable component: nothing to repair (EA's null check)");
        Check(!SitPartRepairCore.NeedsRepair(true, false, 0), "no list: nothing to repair (EA's null check)");
        Check(!SitPartRepairCore.NeedsRepair(false, true, 0), "no component, whatever the list: nothing to repair");
        // EA as shipped: the Adds land in a copy
        Check(SitPartRepairCore.EaCountAfter(0, 2) == 0 && SitPartRepairCore.EaCountAfter(0, 6) == 0, "EA's repair leaves the stored list empty");
        // the repair on the stored list
        Check(SitPartRepairCore.CountAfter(0, 2) == 2, "a tub gets its 2 parts");
        Check(SitPartRepairCore.CountAfter(0, 6) == 6, "a fountain gets its 6 parts");
        Check(SitPartRepairCore.CountAfter(2, 2) == 2 && SitPartRepairCore.CountAfter(1, 6) == 1, "a list with parts keeps its count");
        Check(SitPartRepairCore.CountAfter(0, 0) == 0, "no parts known: nothing added");
        Console.WriteLine("sitpartrepair selftest: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
