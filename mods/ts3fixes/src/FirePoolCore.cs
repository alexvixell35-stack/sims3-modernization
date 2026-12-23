namespace Ts3Fixes
{
    // Game-independent rules of FirePool.cs (docs/2367). Self-check: tools/selftest/firepool.
    public static class FirePoolCore
    {
        // firesvcnull: a NullReferenceException out of ReactToFire.DoHumanReactions is the situation lookup at its end
        // when the actor was a repoman or burglar at the start and has no service situation now. Anything else is rethrown.
        public static bool SwallowFireThrow(bool on, bool hadService, bool hasSituationNow) { return on && hadService && !hasSituationNow; }

        // reporeschedfire: RepoWithRegularRouting.Init with a fire on the lot after a rescheduled visit pushes nothing.
        // 0 = EA, 1 = leave (EA's SetStateToLeave), 2 = would leave (switch off).
        public static int RepoInit(bool on, bool fire, bool rescheduled)
        {
            if (!fire || !rescheduled) return 0;
            return on ? 1 : 2;
        }

        // poolstraypet: GetOutOfPool's distress rescue throws on Actor.LotHome for a pet with no home. Rescue to the
        // current lot instead when every condition of EA's rescue branch holds and the current lot is a real lot.
        public static bool PoolRescue(bool on, bool isPet, bool homeless, bool swimming, bool distress, bool realLot)
        {
            return on && isPet && homeless && swimming && distress && realLot;
        }
    }
}
