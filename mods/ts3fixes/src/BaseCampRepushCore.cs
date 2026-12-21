namespace Ts3Fixes
{
    // Game-independent rule of basecamprepush (BaseCampRepush.cs, docs/2583). Self-check: tools/selftest/basecamprepush.
    public static class BaseCampRepushCore
    {
        public const int kEa = 0;       // EA's SimulateRole body runs
        public const int kKeepTrip = 1; // night, not at the camp, already on its way there: EA's cancel + re-push skipped this tick
        public const int kNoLot = 2;    // night, no current lot: EA's body would throw on LotCurrent; nothing else in it applies
        // mutant: ["trip restarted","if (tripUnderway) return kKeepTrip;",""]
        public static int Decide(bool on, bool active, bool simThere, bool night, bool lotNull, bool atCamp, bool tripUnderway)
        {
            if (!on || !active || !simThere || !night) return kEa;
            if (lotNull) return kNoLot;
            if (atCamp) return kEa;
            if (tripUnderway) return kKeepTrip;
            return kEa;
        }
    }
}
