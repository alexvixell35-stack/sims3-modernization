namespace Ts3Fixes
{
    // Game-independent decision of roommateswitch (RoommateSwitch.cs, docs/2131), free of game types so the offline
    // self-test (tools/selftest/roommateswitch) compiles it alone.
    public static class RswCore
    {
        public const int Ea = 0, Pause = 1, Would = 2;

        // listed: ids in RoommateManager.mRoommates; inActive: of them, Sims of the active household; inOther: Sims found
        // in another household (ids that resolve to no household count in neither). The service is another household's
        // when it lists roommates, none of them live with the active household and at least one lives elsewhere. A list
        // of only unresolved ids is left to EA (and the core build's KickExistingRoommates patch); an empty list cannot
        // be told apart from the active household's own fresh service, so it is EA's too.
        public static int Decide(bool on, bool hh, int listed, int inActive, int inOther)
        {
            if (listed <= 0 || inActive > 0 || inOther <= 0) return Ea;
            return on && hh ? Pause : Would;
        }
    }
}
