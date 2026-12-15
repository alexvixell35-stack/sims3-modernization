namespace Ts3Fixes
{
    // Pure decisions of CatchupTimed.cs (docs/404 ranks 1-5; docs/370 54.9). Each row is inert without its switch (on = switch and
    // cloudedborn where the row needs a born lot). No game types: compiled offline by tools/selftest/farsimshells (area TIMED).
    public static class CatchupTimedCore
    {
        // ranks 1 / 4: the lot a holiday party, gift pile or protest is placed on pages in first when it is a born row. Born lots hold
        // no household home (mark rules 3-5), so only a non-household lot ever answers true.
        public static bool PageLot(bool hasLot, bool on, bool born) { return hasLot && on && born; }

        // rank 2: holiday lights re-applied at a page-in. Needs our own record of lit settings for that lot (kept in memory only) and
        // the engine reporting them lost. The household's own lot is never touched (unknown scope counts as household).
        public static bool LightsReapply(bool on, bool recordedLit, bool engineLit, bool householdOrUnknown) { return on && recordedLit && !engineLit && !householdOrUnknown; }
        // rank 2 record: a set call with enable = false forgets the lot, enable = true keeps its settings
        public static bool LightsKeep(bool enable) { return enable; }

    }
}
