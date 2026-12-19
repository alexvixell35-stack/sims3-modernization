namespace Ts3Fixes
{
    // Game-independent decision of moveinrejectonce (MoveInRejectOnce.cs, docs/2166), free of game types so the offline
    // self-test (tools/selftest/moveinrejectonce) compiles it alone.
    public static class MirCore
    {
        public const int Ea = 0, Skip = 1, Would = 2;

        // sameSim: this call is for the same SocialComponent as the previous call; sameTick: SimClock.CurrentTicks has not
        // moved since then. EA's NPCAskToMoveIn.Run calls OnMoveInRequestRejected twice in a row, with no yield between,
        // when the player says no; only that repeat (same Sim, same tick) is skipped. Any other call is EA's.
        public static int Decide(bool on, bool hh, bool sameSim, bool sameTick)
        {
            if (!sameSim || !sameTick) return Ea;
            return on && hh ? Skip : Would;
        }
    }
}
