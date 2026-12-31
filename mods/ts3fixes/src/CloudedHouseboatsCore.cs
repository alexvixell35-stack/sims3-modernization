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
    }
}
