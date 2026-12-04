using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent must-load rules of clouded progressive world load (docs/370). One implementation: Boundless Atlas
    // calls these rules (born-paged, P1 paging) instead of keeping its own copy (docs/370 §4). Self-check:
    // tools/selftest/cloudedcensus.
    //
    // A lot is "cloudable" (may be born paged at world load and loaded progressively later) only when every fact is
    // known and none makes it must-load. Unknown counts as must-load (household rule: unknown scope = household).
    public static class CloudedCore
    {
        // contract version Atlas checks before calling (docs/370 §4.3); bump on any change of rules or signatures
        // 2 (2026-12-04): ScriptRefers rule, vacant homes later (policy flag), RectDist, ReloadPlan
        public const int kApiVersion = 2;

        public const int kNo = 0, kYes = 1, kUnknown = -1;

        // Facts of one lot at world load. Every field starts unknown, so a fact the caller forgot refuses.
        public sealed class LotFacts
        {
            public int WorldLot = kUnknown, HouseholdKnown = kUnknown, ActiveLot = kUnknown, HouseholdHome = kUnknown;
            public int Residential = kUnknown, Occupied = kUnknown, HouseholdProperty = kUnknown, Houseboat = kUnknown;
            public int SimsOn = kUnknown, HouseholdNear = kUnknown, CameraNear = kUnknown, SimRefers = kUnknown;
            public int PurchasableVenue = kUnknown, FutureWorld = kUnknown, TombOrShell = kUnknown;
            // a role giver, situation or service request points at the lot with no Sim present (tourists are RoleTourist roles)
            public int ScriptRefers = kUnknown;
            public int Objects = -1;              // -1 = unknown
            public string PinnedObject;           // null = none found; else "rabbit hole", "urnstone", "class X", "unknown scope X"
            public int ObjectsScanned = kUnknown; // kYes once every object was looked at
        }

        // Must-load reasons, in rule order (the first that holds is reported). 0 = cloudable.
        public const int kCloudable = 0, kUnknownFact = 1, kWorldLot = 2, kNoHousehold = 3, kActive = 4, kHome = 5,
            kHouseholdProperty = 6, kHouseboat = 7, kSimsOn = 8, kHouseholdNear = 9, kCameraNear = 10, kSimRefers = 11,
            kFutureWorld = 12, kResidential = 13, kOccupied = 14, kPurchasable = 15, kTombOrShell = 16, kPinned = 17, kNoObjects = 18,
            kScriptRefers = 19, kReasonCount = 20;

        static readonly string[] sNames = { "cloudable", "unknown fact", "world lot", "active household unknown", "active lot",
            "household home", "household property", "houseboat", "a Sim is on the lot", "near a household Sim", "near the camera",
            "a Sim refers to the lot", "future world", "residential (story progression needs it)", "a household lives here",
            "purchasable venue type", "tomb room or apartment shell", "pinned object", "no objects",
            "a role, situation or service refers to the lot" };

        public static string Name(int reason) { return reason >= 0 && reason < sNames.Length ? sNames[reason] : "reason " + reason; }

        // Classes whose world-start fixup walks every lot or object once and never runs for an object created later
        // (Atlas docs/038 §5; moved here from Atlas Born.cs). A lot holding one is must-load until that fixup is replayed
        // at page-in (docs/370 package P6).
        static readonly Dictionary<string, bool> sPinClasses = new Dictionary<string, bool>();
        static CloudedCore()
        {
            foreach (string c in new string[] { "Bed", "Crib", "Counter", "BarProfessional", "PoolBar", "DigitalFishTank", "FishTank",
                "HoloGraphicPlantObject", "StereoCommunity", "TV", "HorseJump", "MinorPetBirdLarge", "BuffetTable", "TimePortal",
                "VelvetRopes", "ClothingPedestal", "KeystonePanel", "TombRoomMarker", "ObjectSpawner", "Mailbox", "BuyModeSuite",
                "SeasonalLotMarker", "TreasureSpawnPoint", "TubeElevator", "ElevatorInterior", "Scrap", "BikeRack", "MooringPost",
                "ParkingSpace", "Vehicle", "PublicRoomMarker", "BuildableShell" }) sPinClasses[c] = true;
        }

        // Class pin by type name; the caller walks the base types and asks for each.
        public static bool PinClass(string typeName) { return typeName != null && sPinClasses.ContainsKey(typeName); }

        public static int Decide(LotFacts f) { return Decide(f, false); }

        // vacantLater (Rodney 2026-12-04): a residential lot no household lives on may load later under fog. The caller
        // must page it in first when real estate, move-in or Edit Town touches it (docs/370 §6 P2). Off: P1 rule 12 holds.
        public static int Decide(LotFacts f, bool vacantLater)
        {
            if (f == null) return kUnknownFact;
            // order: identity, household and Sims first (the household exemption), then world state, then the lot's contents
            if (f.WorldLot != kNo) return f.WorldLot == kYes ? kWorldLot : kUnknownFact;
            if (f.HouseholdKnown != kYes) return f.HouseholdKnown == kNo ? kNoHousehold : kUnknownFact;
            int[] rule = { kActive, kHome, kHouseholdProperty, kHouseboat, kSimsOn, kHouseholdNear, kCameraNear, kSimRefers, kScriptRefers, kFutureWorld, kResidential, kOccupied, kPurchasable, kTombOrShell };
            int[] val = { f.ActiveLot, f.HouseholdHome, f.HouseholdProperty, f.Houseboat, f.SimsOn, f.HouseholdNear, f.CameraNear, f.SimRefers, f.ScriptRefers, f.FutureWorld, f.Residential, f.Occupied, f.PurchasableVenue, f.TombOrShell };
            for (int i = 0; i < rule.Length; i++)
            {
                if (rule[i] == kResidential && val[i] == kYes && vacantLater && f.Occupied == kNo) continue;  // vacant home: later
                if (val[i] == kYes) return rule[i];
                if (val[i] != kNo) return kUnknownFact;
            }
            if (f.ObjectsScanned != kYes || f.Objects < 0) return kUnknownFact;
            if (f.PinnedObject != null) return kPinned;
            if (f.Objects == 0) return kNoObjects;
            return kCloudable;
        }

        // [inferred, docs/51 §659] main-thread object instantiation cost at world load, Sunset Valley: LoadLots 9.85-10.08 s
        // for 11,948 objects (Atlas docs/033 §3, s3 docs/39 §10.1) = 0.85 ms per object. Script PostLoad is extra, unmeasured.
        public const double kMsPerObject = 0.85;
        public static double EstimateMs(int objects) { return objects <= 0 ? 0 : objects * kMsPerObject; }

        // Distance from (px, pz) to the rectangle of the lot's four corners (any order), 0 inside. Moved from Atlas
        // LotFootprint.RectDist (G-666): corners sorted by angle around their mean, so a crossed list still gives the
        // rectangle. Never farther than the centre distance, so near-lot refusals only get stricter.
        public static float RectDist(float[] xs, float[] zs, float px, float pz)
        {
            double cx = (xs[0] + xs[1] + xs[2] + xs[3]) / 4.0, cz = (zs[0] + zs[1] + zs[2] + zs[3]) / 4.0;
            int[] o = { 0, 1, 2, 3 };
            double[] a = new double[4];
            for (int i = 0; i < 4; i++) a[i] = Math.Atan2(zs[i] - cz, xs[i] - cx);
            Array.Sort(a, o);
            bool inside = true; double best = double.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                double x0 = xs[o[i]], z0 = zs[o[i]], x1 = xs[o[(i + 1) % 4]], z1 = zs[o[(i + 1) % 4]];
                double ex = x1 - x0, ez = z1 - z0, wx = px - x0, wz = pz - z0;
                if (ex * wz - ez * wx < 0) inside = false;   // counter-clockwise order: inside is left of every edge
                double len = ex * ex + ez * ez, t = len > 0 ? (wx * ex + wz * ez) / len : 0;
                if (t < 0) t = 0; else if (t > 1) t = 1;
                double dx = px - (x0 + t * ex), dz = pz - (z0 + t * ez), d = dx * dx + dz * dz;
                if (d < best) best = d;
            }
            return inside ? 0f : (float)Math.Sqrt(best);
        }

        // Reload of a save whose manifest names born (still empty) lots (docs/370 §4.2, Rodney 2026-12-04: never load them
        // empty). Same world file (size and time match): the lot comes back born and pages in later, checked against its
        // recorded vanilla object count. World file changed: refill the lot from the current world file the way EA fills a
        // lot it has never seen (no count check, counts recorded anew, one notice per load). Lot gone from the current
        // world: nothing to fill, logged. Unknown world-file facts (size or time 0) count as changed: refill, never empty.
        public const int kPlanBornChecked = 0, kPlanRefill = 1, kPlanGone = 2;
        public static int ReloadPlan(ulong manSize, ulong manTime, ulong curSize, ulong curTime, bool lotInWorld)
        {
            if (!lotInWorld) return kPlanGone;
            bool same = manSize != 0 && manTime != 0 && manSize == curSize && manTime == curTime;
            return same ? kPlanBornChecked : kPlanRefill;
        }
    }
}
