namespace Ts3Fixes
{
    // The game-independent rules of GiftLetter.cs (docs/12539), also compiled into tools/selftest/giftletter.
    public static class GiftLetterCore
    {
        public const int Leave = -2, Nobody = -1;

        // giftpileorder: the Sim at `index` of the `count` Sims ready leaves while it is his turn. Returns the index of the Sim
        // the turn is set back to, Nobody when he was the first (EA then begins at the first one left, the next in turn), Leave
        // when he is not in the list or the only one.
        public static int TurnBefore(int index, int count)
        {
            if (index < 0 || index >= count || count < 2) return Leave;
            return index - 1;
        }

        // EA's pick after the removal: the one after the current Sim, from the start past the end or when he is not found.
        public static int EaNext(int currentIndex, int count) { return currentIndex + 1 >= count ? 0 : currentIndex + 1; }

        // letterdeadreply: a reply whose writer is dead and no playable ghost. A dead Sim who lives in a home of his own (a
        // playable ghost who has no body right now) is alive here.
        public static bool DeadReply(bool reply, bool dead, bool playableGhost, bool livesInAHome) { return reply && dead && !playableGhost && !livesInAHome; }
    }
}
