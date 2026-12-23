namespace Ts3Fixes
{
    // Game-independent rules of the basement sweep fixes (BasementSweep.cs, docs/728), kept apart for the offline self-test.
    public static class BasementSweepCore
    {
        public const int kEa = 0;     // EA's own code covers this case: nothing to add
        public const int kWould = 1;  // a case EA gets wrong, switch off: counted only
        public const int kRun = 2;    // a case EA gets wrong, switch on: act

        // EA's Lot.GetRandomPosition with no validFloors walks its static list sRandomLevels = 0..4
        // (`for (sbyte b = 0; b < 5; b++)`), so a basement level (< 0) is never picked.
        public const int kEaTop = 4;
        // Deepest level this fix adds, a guard against a bad lowest-level read (EA's basements are a few levels deep).
        public const int kDeepest = -16;

        // randposbasement: callerFloors = the caller gave its own floor list (EA's choice, kept); insideValid false = an
        // outdoor-only pick (a basement has no outdoors, kept); lowest = the lot's lowest display level.
        public static int DecideRandPos(bool on, bool callerFloors, bool insideValid, int lowest)
        {
            if (callerFloors || !insideValid || lowest >= 0) return kEa;
            return on ? kRun : kWould;
        }

        // EA's 0..4 plus the lot's basement levels lowest..-1 (EA shuffles the list per call either way).
        public static sbyte[] Levels(int lowest)
        {
            if (lowest < kDeepest) lowest = kDeepest;
            if (lowest > 0) lowest = 0;
            sbyte[] r = new sbyte[kEaTop - lowest + 1];
            for (int i = 0; i < r.Length; i++) r[i] = (sbyte)(lowest + i);
            return r;
        }

        // A basement level of a lot: below 0 and not below the lot's lowest display level (shared by the fixes here).
        public static bool IsBasementLevel(int level, int lowest)
        {
            return level < 0 && level >= lowest && level >= kDeepest;
        }

        // basementgreet(hh): EA's Sim.RoomChanged greets a visitor who walks inside a residential lot it does not own
        // (GreetSimOnLot) only when `Level >= 0`, so one who comes in on a basement level (a walk-out basement door) stays
        // ungreeted until it reaches level 0. A swimming Sim is on level -1 too (pool water): inWater keeps EA's skip for it.
        public static int DecideGreet(bool on, int level, int lowest, bool inWater)
        {
            if (inWater || !IsBasementLevel(level, lowest)) return kEa;
            return on ? kRun : kWould;
        }

        // A point the fixed list returned on a basement level is kept only inside a room (room id > 0): an "outside" tile
        // there is under ground.
        public static bool KeepBasementPoint(int level, int roomId)
        {
            return level >= 0 || roomId > 0;
        }

        // sprinklersnowshelter: EA's Sprinkler.TurnOnUpgradedSprinkler (the 5 am auto-water alarm) runs only while no snow lies
        // (`!SeasonsManager.Enabled || CurrentSnowLevel == None`), indoors too. EA's own shelter rule (Plant.UpdateSeasonalState:
        // greenhouse, or not outside and under a roof or floor) keeps indoor plants out of winter dormancy, so they still need water;
        // Autonomy's heavy-snow block also exempts sheltered objects. ready = auto-water set, not on, not changing.
        public static int DecideSnow(bool on, bool seasons, bool snow, bool ready, bool sheltered)
        {
            if (!seasons || !snow || !ready || !sheltered) return kEa;
            return on ? kRun : kWould;
        }
    }
}
// mutant: ["caller floor list overridden","if (callerFloors || !insideValid || lowest >= 0) return kEa;","if (!insideValid || lowest >= 0) return kEa;"]
// mutant: ["outdoor pick gets a basement","if (callerFloors || !insideValid || lowest >= 0) return kEa;","if (callerFloors || lowest >= 0) return kEa;"]
// mutant: ["greet switch ignored","if (inWater || !IsBasementLevel(level, lowest)) return kEa;\n            return on ? kRun : kWould;","if (inWater || !IsBasementLevel(level, lowest)) return kEa;\n            return kRun;"]
// mutant: ["swimmer greeted","if (inWater || !IsBasementLevel(level, lowest)) return kEa;","if (!IsBasementLevel(level, lowest)) return kEa;"]
// mutant: ["underground tile kept","return level >= 0 || roomId > 0;","return true;"]
// mutant: ["snow on an outdoor sprinkler","if (!seasons || !snow || !ready || !sheltered) return kEa;","if (!seasons || !snow || !ready) return kEa;"]
