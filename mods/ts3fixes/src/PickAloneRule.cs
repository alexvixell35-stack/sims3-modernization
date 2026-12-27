namespace Ts3Fixes
{
    // pickalone / pickaloneno (docs/12549): the pure rules, without a game type. tools/selftest/pickalone/run.ts compiles this file alone.
    public static class PickAloneRule
    {
        public const int kArcade = 1, kCatToy = 2, kDart = 3, kJuice = 4, kSculpt = 5;              // the choice is a Sim
        public const int kHarvest = 6, kGate = 7, kHerb = 8, kBurn = 9, kNanite = 10;                // the choice is an item he uses up
        public const int kBug = 11;                                                                  // EA draws a bug for townspeople itself
        public const int kObserve = 12, kFairyHouse = 13, kTrain = 14, kWardrobe = 15;               // never his own idea
        public const int kLast = 15;

        public const int kLeave = 0, kFill = 1, kRefuse = 2;

        public static bool PicksSim(int order) { return order >= kArcade && order <= kSculpt; }

        // What happens when he has the idea himself and nothing is picked. played: he belongs to the household being played.
        public static int Act(int order, bool played)
        {
            if (order < kArcade || order > kLast) return kLeave;
            if (order >= kObserve) return kRefuse;
            if (order <= kJuice) return kFill;
            if (played) return kRefuse;  // costs his money or uses up his things: the player's decision
            return order == kBug ? kLeave : kFill;
        }

        // May this Sim be the one? A townsperson never takes a Sim of the played household.
        public static bool SimOk(bool actorPlayed, bool simPlayed, bool asleep, bool busy, bool atWork)
        {
            return (actorPlayed || !simPlayed) && !asleep && !busy && !atWork;
        }
    }
}
