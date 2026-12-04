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

        // limoleak: a scam-artist limo noted during one of the three leak sites is destroyed when the site returns if it is
        // still out of the world, nobody drives it and it is not the Sim's reserved vehicle.
        public static bool LimoDrop(bool inWorld, bool hasDriver, bool reserved)
        {
            return !inWorld && !hasDriver && !reserved;
        }

        // mailroute: a mailbox route asked with doRoute false whose plan did not succeed goes back to the caller as null
        // (every such caller then plans to the lot), instead of a failed or unplanned route the caller would run.
        public static bool MailDrop(bool doRoute, bool haveRoute, bool planned)
        {
            return !doRoute && haveRoute && !planned;
        }

        // lockvisit: may a trip to a lot be refused or recorded at all? Autonomous asks below user-directed priority only;
        // household Sims only with the hh switch; never a selectable Sim's or a player order.
        public static bool LockScope(bool autonomous, bool userDirected, bool household, bool hhOn)
        {
            return autonomous && !userDirected && (!household || hhOn);
        }

        // lockvisit: every door of the target lot is locked to the Sim (at least one door), the Sim is not on it
        public static bool LockAll(int doors, int locked, bool onTarget)
        {
            return doors > 0 && locked == doors && !onTarget;
        }

        // lockvisit: a recorded failure still refuses the trip while it is younger than the ttl (sim-minutes) and the doors
        // are still all locked; a clock that went back is stale
        public static bool LockRefuse(float now, float at, float ttl, bool allLocked)
        {
            return allLocked && now >= at && now - at <= ttl;
        }
    }
}
