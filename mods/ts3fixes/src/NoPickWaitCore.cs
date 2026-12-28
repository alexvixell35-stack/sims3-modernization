namespace Ts3Fixes
{
    // nopickwait (NoPickWait.cs): the game-independent rules. Offline self-check: tools/selftest/nopickwait.
    public static class NoPickWaitCore
    {
        public const int kHousehold = 0, kSeen = 1, kUnseen = 2;

        // Sim-minutes to wait after the n-th empty search in a row (n from 1). 5 is EA's own idle delay (kAutonomyDelayNormal).
        // The household never waits longer than that. 30 is the cap because an unseen Sim's needs are updated by its search only.
        public static float Minutes(int scope, int n)
        {
            if (scope == kHousehold || n < 1) return 5f;
            int k = n > 3 ? 3 : n;
            return (scope == kSeen ? 5f : 10f) * k;
        }

        // since: sim-minutes since the empty search. sinceQueueEmpty: since the Sim's queue ran empty; less than since = the Sim
        // did something after that search. same: lot, room, level of detail and conversation are as they were.
        public static bool Holds(float since, float wait, float sinceQueueEmpty, bool same)
        {
            return same && since >= 0f && since < wait && sinceQueueEmpty >= since;
        }
    }
}
