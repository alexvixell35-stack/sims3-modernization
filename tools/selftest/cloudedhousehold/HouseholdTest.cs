using System;
using Ts3Fixes;

// Offline check of the household plan rules (mods/ts3fixes/src/CloudedHouseholdCore.cs, docs/376 §11.8).
static class HouseholdTest
{
    static int fails;
    static void Eq(object want, object got, string what) { if (!Equals(want, got)) { fails++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); } }

    static int Main()
    {
        const int H = CloudedHouseholdCore.kHold, F = CloudedHouseholdCore.kForget, P = CloudedHouseholdCore.kPageIn;
        // Verdict(scopeKnown, near, planned, activeHome, memTight, clouded)
        Eq(H, CloudedHouseholdCore.Verdict(false, false, false, false, true, false), "unknown scope = near: hold");
        Eq(P, CloudedHouseholdCore.Verdict(false, false, false, false, true, true), "unknown scope, clouded: page in");
        Eq(H, CloudedHouseholdCore.Verdict(true, true, false, false, true, false), "near: hold");
        Eq(P, CloudedHouseholdCore.Verdict(true, true, false, false, true, true), "near + clouded (camera / household close): page in");
        Eq(P, CloudedHouseholdCore.Verdict(true, false, true, false, true, true), "planned (going home, route) + clouded: page in");
        Eq(H, CloudedHouseholdCore.Verdict(true, false, true, false, true, false), "planned: hold");
        Eq(H, CloudedHouseholdCore.Verdict(true, false, false, true, true, false), "active household home never forgotten");
        Eq(H, CloudedHouseholdCore.Verdict(true, false, false, false, false, false), "far + unplanned, memory fine: hold (gate)");
        Eq(F, CloudedHouseholdCore.Verdict(true, false, false, false, true, false), "far + unplanned + memory tight: forget");
        Eq(H, CloudedHouseholdCore.Verdict(true, false, false, false, true, true), "far + unplanned, already out: stays out");

        Eq(true, CloudedHouseholdCore.RouteAroundApplies(false, true), "NPC keeps route-around");
        Eq(false, CloudedHouseholdCore.RouteAroundApplies(true, true), "household pages in instead (switch on)");
        Eq(true, CloudedHouseholdCore.RouteAroundApplies(true, false), "switch off: the 12-04 rule as before");

        Eq(true, CloudedHouseholdCore.CarPins(false, false, false), "switch off: every car pins");
        Eq(false, CloudedHouseholdCore.CarPins(true, false, false), "NPC car lifted");
        Eq(true, CloudedHouseholdCore.CarPins(true, true, false), "household car pins");
        Eq(true, CloudedHouseholdCore.CarPins(true, false, true), "reserved car pins");

        Eq(true, CloudedHouseholdCore.CameraNear(100f, 900f, 250f), "eye near");
        Eq(true, CloudedHouseholdCore.CameraNear(900f, 100f, 250f), "target near");
        Eq(false, CloudedHouseholdCore.CameraNear(300f, 300f, 250f), "both far");

        // box 10..20 x 10..20
        Eq(true, CloudedHouseholdCore.SegHitsBox(0, 15, 30, 15, 10, 10, 20, 20, 0), "segment through the lot");
        Eq(true, CloudedHouseholdCore.SegHitsBox(12, 12, 14, 14, 10, 10, 20, 20, 0), "segment inside the lot");
        Eq(false, CloudedHouseholdCore.SegHitsBox(0, 0, 30, 0, 10, 10, 20, 20, 0), "segment beside the lot");
        Eq(false, CloudedHouseholdCore.SegHitsBox(0, 0, 5, 5, 10, 10, 20, 20, 0), "segment ends before the lot");
        Eq(true, CloudedHouseholdCore.SegHitsBox(0, 9.5f, 30, 9.5f, 10, 10, 20, 20, 1), "pad catches a graze");
        Eq(true, CloudedHouseholdCore.SegHitsBox(15, 0, 15, 30, 10, 10, 20, 20, 0), "vertical segment");
        Eq(false, CloudedHouseholdCore.SegHitsBox(25, 0, 25, 30, 10, 10, 20, 20, 0), "vertical segment beside");
        Eq(true, CloudedHouseholdCore.SegHitsBox(0, 0, 30, 30, 10, 10, 20, 20, 0), "diagonal through");

        Console.WriteLine(fails == 0 ? "cloudedhousehold rules ok" : fails + " FAIL");
        return fails == 0 ? 0 : 1;
    }
}
