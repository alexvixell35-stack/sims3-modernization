// Offline checks of clouded lever 2 unit rules (mods/ts3fixes/src/CloudedHouseboatsCore.cs, docs/370 §44).
using System;
using Ts3Fixes;

static class CloudedHouseboatsTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // unit bits round trip, range, native "no row"
        // docs/370 §55: the unit is ext bits 0-3 beside lever 3c (bits 4-31)
        Check(CloudedHouseboatsCore.UnitOf(CloudedHouseboatsCore.UnitBits(7) | 0x30u | 0xABCD00u) == 7, "unit 7 round trip beside the lever 3c bits");
        Check(CloudedHouseboatsCore.UnitBits(0) == 0 && CloudedHouseboatsCore.UnitBits(16) == 0, "unit 0 / 16 give no bits");
        Check(CloudedHouseboatsCore.UnitBits(15) == 0xFu && CloudedHouseboatsCore.UnitBits(12) == 12u, "unit 15 fills the mask; Isla Paradiso's 12 fit");
        Check(CloudedHouseboatsCore.UnitOf(~0u) == 0, "no row (~0) is no unit");
        Check(CloudedHouseboatsCore.UnitOf(0x30u | 0xFFFF00u) == 0, "lever 3c ext bits alone are no unit");

        // candidates: household first, whatever else holds
        Func<bool, bool, bool, bool, bool, bool, bool, bool, int, int> C = CloudedHouseboatsCore.Candidate;
        Check(C(false, true, true, false, true, true, true, false, 0) == CloudedHouseboatsCore.kCandidate, "docked NPC-free hull on its dock: candidate");
        Check(C(false, true, false, false, false, false, false, false, 0) == CloudedHouseboatsCore.kCandidate, "empty dock: candidate");
        Check(C(true, true, false, false, false, false, false, false, 0) == CloudedHouseboatsCore.kHouseholdSails, "household on a houseboat: no port clouds");
        Check(C(false, true, true, true, true, true, true, false, 0) == CloudedHouseboatsCore.kHouseholdBoat, "household (or unknown) houseboat never");
        Check(C(true, true, true, true, true, true, true, false, 0) == CloudedHouseboatsCore.kHouseholdSails, "household rule before the rest");
        Check(C(false, false, false, false, false, false, false, false, 0) == CloudedHouseboatsCore.kNoGangway, "port without gangway");
        Check(C(false, true, true, false, false, true, true, false, 0) == CloudedHouseboatsCore.kHullNotDocked, "hull at sea or sailing");
        Check(C(false, true, true, false, true, false, true, false, 0) == CloudedHouseboatsCore.kHullOffDock, "hull not on the dock lot");
        Check(C(false, true, true, false, true, true, false, false, 0) == CloudedHouseboatsCore.kHullNoLot, "hull not bound to its lot");
        Check(C(false, true, true, false, true, true, true, true, 0) == CloudedHouseboatsCore.kHullBusy, "hull in use or driven");
        Check(C(false, true, false, false, false, false, false, false, 15) == CloudedHouseboatsCore.kUnitsFull && C(false, true, false, false, false, false, false, false, 14) == CloudedHouseboatsCore.kCandidate, "unit numbers full past 15 (the 16th port stays loaded)");

        // whole units only
        Check(CloudedHouseboatsCore.Whole(2, 2) && CloudedHouseboatsCore.Whole(1, 1), "whole unit marks");
        Check(!CloudedHouseboatsCore.Whole(2, 1) && !CloudedHouseboatsCore.Whole(2, 0) && !CloudedHouseboatsCore.Whole(0, 0), "part unit never");

        // split after load
        Check(CloudedHouseboatsCore.Split(2, 1), "one of two born: split");
        Check(!CloudedHouseboatsCore.Split(2, 2) && !CloudedHouseboatsCore.Split(2, 0) && !CloudedHouseboatsCore.Split(1, 1), "whole or none: no split");

        // page order: ports first, then the rest, stable
        int[] o = CloudedHouseboatsCore.PageOrder(new bool[] { false, true, false, true });
        Check(o.Length == 4 && o[0] == 1 && o[1] == 3 && o[2] == 0 && o[3] == 2, "port lots first");

        Console.WriteLine(fails == 0 ? "cloudedhouseboats ok" : fails + " FAIL");
        return fails == 0 ? 0 : 1;
    }
}
