namespace Ts3Fixes
{
    // Game-independent rules of clouded lever 2 (docs/370 §44, switch kCloudedHouseboats, default off): a port (dock) lot, the
    // houseboat hull moored at its Gangway and that hull's houseboat lot are clouded and paged in as one unit. Self-check:
    // tools/selftest/cloudedhouseboats.
    public static class CloudedHouseboatsCore
    {
        // the unit number rides in the skip-list / manifest row ext word, bits 0-3 (docs/370 §55; native stores ext as given,
        // clouded.cpp CL_EXT_UNIT): at most 15 units per world (Isla Paradiso needs 12), a port past the cap stays loaded (kUnitsFull)
        public const uint kUnitMask = 0x0000000Fu;
        public const int kUnitShift = 0, kMaxUnits = 15;
        public static uint UnitBits(int unit) { return unit < 1 || unit > kMaxUnits ? 0u : (uint)unit << kUnitShift; }
        public static int UnitOf(uint ext) { return ext == ~0u ? 0 : (int)((ext & kUnitMask) >> kUnitShift); }   // ~0 = no row

        // why a port lot is no unit candidate (0 = candidate). Household first: a houseboat of the household, of unknown scope, or
        // driven by a player Sim never clouds; while the household owns or stands on any houseboat every port stays loaded (its port
        // pickers list loaded gangways only, so a clouded port would change what the player sees).
        public const int kCandidate = 0, kHouseholdBoat = 1, kHouseholdSails = 2, kNoGangway = 3, kHullNotDocked = 4, kHullOffDock = 5,
            kHullNoLot = 6, kHullBusy = 7, kUnitsFull = 8;
        static readonly string[] sWhy = { "candidate", "household houseboat", "household sails", "no gangway", "hull not docked",
            "hull not on the dock lot", "hull has no houseboat lot", "hull in use or driven", "unit numbers full" };
        public static string Why(int w) { return w >= 0 && w < sWhy.Length ? sWhy[w] : "why " + w; }

        // hull = a Houseboat is bound to the gangway; hullHousehold = its houseboat lot's household is the player's or unknown
        public static int Candidate(bool householdSails, bool gangway, bool hull, bool hullHousehold, bool docked, bool hullOnDock,
            bool hullLot, bool busy, int unitsSoFar)
        {
            if (householdSails) return kHouseholdSails;
            if (hull && hullHousehold) return kHouseholdBoat;
            if (!gangway) return kNoGangway;
            if (hull && !docked) return kHullNotDocked;
            if (hull && !hullOnDock) return kHullOffDock;
            if (hull && !hullLot) return kHullNoLot;
            if (hull && busy) return kHullBusy;
            if (unitsSoFar >= kMaxUnits) return kUnitsFull;
            return kCandidate;
        }

        // a unit is marked only whole: every member cloudable and markable
        public static bool Whole(int members, int markable) { return members > 0 && markable == members; }

        // after a load: some members born, some not (native refused one at load) -> page the born ones in
        public static bool Split(int listed, int born) { return born > 0 && born < listed; }

        // page-in order: port lots first (the hull and gangway come with the dock's layer, the houseboat lot is parented to the hull),
        // then the rest in list order. Returns indices into isPort.
        public static int[] PageOrder(bool[] isPort)
        {
            int[] o = new int[isPort.Length];
            int k = 0;
            for (int i = 0; i < isPort.Length; i++) if (isPort[i]) o[k++] = i;
            for (int i = 0; i < isPort.Length; i++) if (!isPort[i]) o[k++] = i;
            return o;
        }

        // ---- unit re-cloud (docs/370 §78.2, switch cloudedrecloudunits, default off) ----

        // lowest unit number no live row holds (born and re-clouded units share 1..15); 0 = full
        public static int FreeUnit(int[] used)
        {
            for (int u = 1; u <= kMaxUnits; u++)
            {
                bool taken = false;
                foreach (int x in used) if (x == u) taken = true;
                if (!taken) return u;
            }
            return 0;
        }

        // which unit member the re-cloud unit refusal lets through: the op's houseboat lot first, its port lot only once the
        // houseboat lot is out (the hull rides in the port layer; its Dispose would delete a houseboat lot that is still live)
        public static bool UnitLift(ulong lot, ulong opHb, ulong opPort, bool hbOut)
        {
            if (lot == 0) return false;
            if (lot == opHb) return true;
            return lot == opPort && hbOut;
        }

        // the port lot refused after the houseboat lot went out: true = page the houseboat lot back in now (a unit is out
        // whole or not at all); false = a retry (desim in flight) keeps it out until kUnitRetryUs
        public const long kUnitRetryUs = 55000000L;
        public static bool UnitUndo(bool retry, long waitedUs) { return !retry || waitedUs >= kUnitRetryUs; }
    }
}
