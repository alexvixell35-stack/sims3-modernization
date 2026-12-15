namespace Ts3Fixes
{
    // Pure verdicts of the holder harness check (CloudedHolderCheck.cs, docs/370 §63; test audit docs/393 part B, gap 9). The
    // search never pages in the active household's lot. No game types: compiled offline by tools/selftest/farsimshells.
    public static class CloudedHolderCheckCore
    {
        // a born row the search may page in: a known lot, a community lot when asked for, never the active household's lot
        public static bool RowOk(bool hasLot, bool communityOnly, bool community, bool activeHouseholdLot)
        {
            return hasLot && (!communityOnly || community) && !activeHouseholdLot;
        }
        // use-check: the active Sim runs an interaction on the pushed target
        public static bool UseOk(bool running, bool hasTarget, bool onTarget) { return running && hasTarget && onTarget; }
        // horse jumps: fewer than two, or at least one linked after the page-in
        public static bool JumpsOk(int jumps, int linked) { return jumps < 2 || linked > 0; }
        // a spawner over its capacity after the page-in
        public static bool OverCapacity(int items, int max) { return items > max; }
        // weather stone: live (or EA would not spawn one), and not beside a lot still out
        public static bool StoneOk(bool live, bool shouldSpawn, bool onOutLot) { return (live || !shouldSpawn) && !onOutLot; }
    }
}
