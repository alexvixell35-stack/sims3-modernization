namespace Ts3Fixes
{
    // Game-independent rules of bathtwin / bathtwinhh (BathTwin.cs, docs/953). Offline selftest: tools/selftest/bathtwin.
    public static class BathTwinCore
    {
        public const int kNone = 0, kGo = 1, kWould = 2, kExempt = 3, kNoFree = 4, kOrder = 5;
        public static readonly string[] kNames = { "none", "go", "would", "exempt", "no free twin", "player's order" };

        // Which fixtures bathtwin handles. kKindLsw: lineswitch's bathroom group (Toilet, Sink, IShowerable, Bathtub).
        // AllInOneBathroom and SonicShower (Into the Future) derive from GameObject only, so lineswitch leaves them out;
        // bathtwin takes them for their use interactions only (not repair, vomit, put out self, woohoo).
        public const int kKindNone = 0, kKindLsw = 1, kKindAllInOne = 2, kKindSonic = 3;

        // #914 review: a twin to send the Sim to must not stand in the locked room (the ranking puts the same room first and
        // the search tries only two plans, so a free twin in the second bathroom was never tried).
        public static bool Candidate(bool inLockedRoom) { return !inLockedRoom; }

        public static int Kind(bool lswBath, bool allInOne, bool sonic, string interactionName)
        {
            if (lswBath) return kKindLsw;
            if (allInOne) return interactionName == "UseAllInOneBathroom" ? kKindAllInOne : kKindNone;
            if (sonic) return interactionName == "QuickieCleanse" || interactionName == "PowerCleanse" ? kKindSonic : kKindNone;
            return kKindNone;
        }

        // A Sim whose walk to a toilet, sink, shower or bath ended at a privacy-locked room (standwaitlocked gave up).
        // facility: the action's target is one of those (lineswitch's bathroom group); human: not a pet or horse;
        // autonomous: the Sim picked it itself (a player's order is never redirected, and the game never privacy-locks
        // one anyway); found: a free object of the same kind outside that room passes the same action's test and a plan
        // to it works (so no player-locked door and no other privacy lock is on the way).
        public static int Decide(bool on, bool inScope, bool facility, bool human, bool autonomous, bool found)
        {
            if (!facility || !human) return kNone;
            if (!autonomous) return kOrder;
            if (!found) return kNoFree;
            if (!on) return kWould;
            if (!inScope) return kExempt;
            return kGo;
        }
    }
}
