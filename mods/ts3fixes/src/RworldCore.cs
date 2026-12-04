namespace Ts3Fixes
{
    // Game-independent rules of landmemo and vehpick (docs/984). Offline self-check: tools/selftest/rworld.
    public static class RworldCore
    {
        // landmemo: a kept answer is served while its age is within the ttl (ticks) and the pond state it was taken in still
        // holds; a clock that went back (new world, rewind) is stale.
        public static bool LandFresh(long now, long at, long ttl, bool frozenNow, bool frozenAt)
        {
            return frozenNow == frozenAt && now >= at && now - at <= ttl;
        }

        // landmemo: whether a call may use the memo at all. Live mode only (build/buy and edit town change terrain and lots),
        // the sim thread only, and no point on a houseboat lot (a houseboat moves, so its lot moves with it).
        public static bool LandMemoable(bool live, bool onWorker, bool houseboat1, bool houseboat2)
        {
            return live && !onWorker && !houseboat1 && !houseboat2;
        }

        // landmemo: rows kept at most; a full table is cleared (the next calls refill it).
        public const int kLandRows = 1024;

        public static bool LandFull(int rows) { return rows >= kLandRows; }

        // vehpick: the preferred vehicle is hidden for one call when the caller asked for no bikes and it is a bike or a
        // broom that is not the vehicle of the Sim's current interaction (EA returns that one first, before any bike rule).
        public static bool PickHide(bool allowBikes, bool preferredIsBikeOrBroom, bool preferredIsCurrent)
        {
            return !allowBikes && preferredIsBikeOrBroom && !preferredIsCurrent;
        }
    }
}
