using System;
using Ts3Fixes;

// Offline self-check of CloudedCore (docs/370): the must-load rules of clouded progressive world load.
static class CloudedCensusTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    // a community lot that passes every rule
    static CloudedCore.LotFacts Clear()
    {
        CloudedCore.LotFacts f = new CloudedCore.LotFacts();
        f.WorldLot = f.ActiveLot = f.HouseholdHome = f.HouseholdProperty = f.Houseboat = f.SimsOn = f.HouseholdNear = f.CameraNear = 0;
        f.SimRefers = f.ScriptRefers = f.FutureWorld = f.Residential = f.Occupied = f.PurchasableVenue = f.TombOrShell = 0;
        f.HouseholdKnown = 1; f.ObjectsScanned = 1; f.Objects = 120;
        return f;
    }

    static void Main()
    {
        Check(CloudedCore.Decide(Clear()) == CloudedCore.kCloudable, "a clear community lot is cloudable");
        Check(CloudedCore.Decide(new CloudedCore.LotFacts()) == CloudedCore.kUnknownFact, "all unknown = must load");
        Check(CloudedCore.Decide(null) == CloudedCore.kUnknownFact, "null facts = must load");

        // every single fact: unknown refuses, yes refuses with its own reason
        string[] names = { "ActiveLot", "HouseholdHome", "HouseholdProperty", "Houseboat", "SimsOn", "HouseholdNear", "CameraNear", "SimRefers",
            "ScriptRefers", "FutureWorld", "Residential", "Occupied", "PurchasableVenue", "TombOrShell" };
        int[] reasons = { CloudedCore.kActive, CloudedCore.kHome, CloudedCore.kHouseholdProperty, CloudedCore.kHouseboat, CloudedCore.kSimsOn,
            CloudedCore.kHouseholdNear, CloudedCore.kCameraNear, CloudedCore.kSimRefers, CloudedCore.kScriptRefers, CloudedCore.kFutureWorld, CloudedCore.kResidential,
            CloudedCore.kOccupied, CloudedCore.kPurchasable, CloudedCore.kTombOrShell };
        for (int i = 0; i < names.Length; i++)
        {
            foreach (int v in new int[] { 1, -1, 2 })
            {
                CloudedCore.LotFacts f = Clear();
                typeof(CloudedCore.LotFacts).GetField(names[i]).SetValue(f, v);
                int want = v == 1 ? reasons[i] : CloudedCore.kUnknownFact;
                Check(CloudedCore.Decide(f) == want, names[i] + "=" + v + " gives " + CloudedCore.Name(CloudedCore.Decide(f)));
            }
        }

        CloudedCore.LotFacts g = Clear(); g.WorldLot = 1; Check(CloudedCore.Decide(g) == CloudedCore.kWorldLot, "world lot");
        g = Clear(); g.WorldLot = -1; Check(CloudedCore.Decide(g) == CloudedCore.kUnknownFact, "world lot unknown");
        g = Clear(); g.HouseholdKnown = 0; Check(CloudedCore.Decide(g) == CloudedCore.kNoHousehold, "no active household = must load");
        g = Clear(); g.HouseholdKnown = -1; Check(CloudedCore.Decide(g) == CloudedCore.kUnknownFact, "household unknown");
        g = Clear(); g.ObjectsScanned = 0; Check(CloudedCore.Decide(g) == CloudedCore.kUnknownFact, "objects not scanned");
        g = Clear(); g.Objects = -1; Check(CloudedCore.Decide(g) == CloudedCore.kUnknownFact, "object count unknown");
        g = Clear(); g.Objects = 0; Check(CloudedCore.Decide(g) == CloudedCore.kNoObjects, "empty lot has nothing to skip");
        g = Clear(); g.PinnedObject = "rabbit hole"; Check(CloudedCore.Decide(g) == CloudedCore.kPinned, "pinned object");
        // household rules win over contents: the active lot with a pin reports the active lot
        g = Clear(); g.ActiveLot = 1; g.PinnedObject = "x"; Check(CloudedCore.Decide(g) == CloudedCore.kActive, "household reason first");

        Check(CloudedCore.PinClass("ParkingSpace") && CloudedCore.PinClass("Counter") && !CloudedCore.PinClass("Chair") && !CloudedCore.PinClass(null), "pin classes");
        Check(Math.Abs(CloudedCore.EstimateMs(100) - 85) < 0.001 && CloudedCore.EstimateMs(-1) == 0, "estimate");
        for (int r = 0; r < CloudedCore.kReasonCount; r++) Check(!CloudedCore.Name(r).StartsWith("reason "), "name of reason " + r);
        Check(CloudedCore.Name(CloudedCore.kReasonCount).StartsWith("reason "), "reason count matches the names");

        // vacant homes later: only a known-vacant residential lot; occupied or unknown occupancy stays must-load
        g = Clear(); g.Residential = 1;
        Check(CloudedCore.Decide(g) == CloudedCore.kResidential && CloudedCore.Decide(g, true) == CloudedCore.kCloudable, "vacant home later");
        g.Occupied = 1; Check(CloudedCore.Decide(g, true) == CloudedCore.kResidential, "occupied home stays");
        g.Occupied = -1; Check(CloudedCore.Decide(g, true) == CloudedCore.kResidential, "occupancy unknown stays");
        g = Clear(); g.Residential = 1; g.ScriptRefers = 1; Check(CloudedCore.Decide(g, true) == CloudedCore.kScriptRefers, "script ref wins over vacant later");
        g = Clear(); g.Residential = 1; g.HouseholdHome = 1; Check(CloudedCore.Decide(g, true) == CloudedCore.kHome, "household home never later");
        g = Clear(); g.Residential = 1; g.PinnedObject = "x"; Check(CloudedCore.Decide(g, true) == CloudedCore.kPinned, "vacant home with pin stays");

        // lot rectangle distance: inside 0, edge distance, crossed corner order, rotated lot
        float[] xs = { 0, 20, 20, 0 }, zs = { 0, 0, 30, 30 };
        Check(CloudedCore.RectDist(xs, zs, 10, 10) == 0f, "rect inside");
        Check(Math.Abs(CloudedCore.RectDist(xs, zs, 25, 10) - 5) < 1e-4, "rect side");
        Check(Math.Abs(CloudedCore.RectDist(xs, zs, 23, 34) - 5) < 1e-4, "rect corner");
        float[] cx = { 0, 20, 0, 20 }, cz = { 0, 30, 30, 0 };
        Check(Math.Abs(CloudedCore.RectDist(cx, cz, 25, 10) - 5) < 1e-4 && CloudedCore.RectDist(cx, cz, 10, 10) == 0f, "rect crossed order");
        float[] rx = { 0, 10, 0, -10 }, rz = { -10, 0, 10, 0 };   // 45 degree diamond
        Check(CloudedCore.RectDist(rx, rz, 0, 0) == 0f && Math.Abs(CloudedCore.RectDist(rx, rz, 10, 10) - (float)Math.Sqrt(50)) < 1e-3, "rect rotated");
        // the rectangle is never farther than the P1 centre-minus-64 m rule for a 64 m lot
        float[] bx = { 0, 64, 64, 0 }, bz = { 0, 0, 64, 64 };
        Check(CloudedCore.RectDist(bx, bz, 300, 32) <= (float)Math.Sqrt(268 * 268) , "rect never farther than centre distance");

        // reload plan: same world file = born checked; changed or unknown = refill (never empty); lot gone = gone
        Check(CloudedCore.ReloadPlan(100, 7, 100, 7, true) == CloudedCore.kPlanBornChecked, "plan same file");
        Check(CloudedCore.ReloadPlan(100, 7, 101, 7, true) == CloudedCore.kPlanRefill, "plan size changed");
        Check(CloudedCore.ReloadPlan(100, 7, 100, 8, true) == CloudedCore.kPlanRefill, "plan time changed");
        Check(CloudedCore.ReloadPlan(0, 0, 0, 0, true) == CloudedCore.kPlanRefill, "plan unknown facts refill");
        Check(CloudedCore.ReloadPlan(100, 7, 100, 7, false) == CloudedCore.kPlanGone, "plan lot gone");
        Check(CloudedCore.kApiVersion == 2, "api version 2");

        Console.WriteLine(sFails == 0 ? "cloudedcensus selftest: PASS" : "cloudedcensus selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
