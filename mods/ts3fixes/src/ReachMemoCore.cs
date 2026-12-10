namespace Ts3Fixes
{
    // Game-independent rules of the shared reach memo (ReachMemo.cs, docs/721): windowreachmemo / windowreachmemohh
    // (WindowReachMemo.cs, docs/714), reachmemofire / reachmemofirehh and
    // reachmemodish / reachmemodishhh (ReachMemoDish.cs), reachmemopuddle / reachmemopuddlehh (ReachMemoPuddle.cs).
    // Self-check: tools/selftest/reachmemo.
    public static class ReachMemoCore
    {
        public const int kEa = 0, kWould = 1, kSkip = 2;

        // RoutePlanResultType values (ScriptCore): the failures that say something about the place, not about a moment.
        public const int kNoDestination = 10, kAllObstructed = 15, kNoPath = 16, kPortalLocked = 18;
        // What each site keeps. Windows: only "no destination" (the window's outdoor ring, docs/714). Fires: also the
        // router's path answers (no path, a locked portal), which the stamp ties to the lot's portals and fires.
        public const int kMaskWindow = 1 << kNoDestination;
        public const int kMaskFire = (1 << kNoDestination) | (1 << kAllObstructed) | (1 << kNoPath) | (1 << kPortalLocked);
        // Dish wash spots (sink / dishwasher slot probes, reachmemodish): no destination, no path, a locked portal. Not "all
        // points obstructed": a slot in front of a sink is often blocked by a dish, toy or laundry a Sim dropped in live mode,
        // which moves no portal-cache version, so that answer could outlive the blocker.
        public const int kMaskDish = (1 << kNoDestination) | (1 << kNoPath) | (1 << kPortalLocked);
        // Rain puddle spots (AutonomousSplashInPuddle's PlanToPoint, reachmemopuddle): the same three answers. Not "all points
        // obstructed": a toy or a Sim's dropped object on the puddle moves no portal-cache version.
        public const int kMaskPuddle = (1 << kNoDestination) | (1 << kNoPath) | (1 << kPortalLocked);

        // reachmemopuddle's autonomy test: false only when the lot has valid puddles and every one of them is remembered as
        // out of reach for this Sim (from its room and level). A puddle not yet planned keeps EA's answer.
        public static bool AllRemembered(int valid, int remembered) { return valid > 0 && remembered >= valid; }

        // One verdict per planning call. memoHit: a fresh entry for this target, router and side. probe: the call only
        // probes (no Sim acts on its answer); player: the router is a household or selected Sim acting on its own.
        // on / onHh: the site's two switches (onHh needs on).
        public static int Decide(bool memoHit, bool probe, bool player, bool on, bool onHh)
        {
            if (!memoHit) return kEa;
            bool sw = probe ? on : (player ? on && onHh : on);
            return sw ? kSkip : kWould;
        }

        // The same verdict for a site whose household switch only works with its base switch on (reachmemodish /
        // reachmemodishhh): a household or selected Sim is skipped only when both are on.
        public static int DecideGated(bool memoHit, bool player, bool on, bool onHh)
        {
            return Decide(memoHit, false, player, on, on && onHh);
        }

        // A probe answer is kept only when the probe made exactly one plan of its own (a probe that planned twice, or whose
        // plan another memo answered, says nothing certain about which plan the result belongs to).
        public static bool OnePlan(int plans) { return plans == 1; }

        // Keep an answer only when its result type is in the site's mask. Planner aborts (3), Sim-blocked spots (9, 17),
        // the generic failure (2) and success are never kept: they say nothing lasting about the place.
        public static bool Remember(int resultType, int mask)
        {
            return resultType >= 0 && resultType < 31 && (mask & (1 << resultType)) != 0;
        }

        // An entry is fresh for ttlMinutes sim-minutes after it was stored, while the target has not moved and the lot's
        // stamp (portal-cache version: build / buy exit, door locks, portal objects placed; plus the site's own part) is
        // the same; a clock that went back (another world or save loaded) makes it stale. A zero, negative or absurd
        // tuning falls back to 30.
        public static bool Fresh(float nowMin, float storedMin, float ttlMinutes, bool samePlace, bool sameStamp)
        {
            if (!(ttlMinutes > 0) || ttlMinutes > 1440) ttlMinutes = 30;
            return samePlace && sameStamp && nowMin >= storedMin && nowMin - storedMin < ttlMinutes;
        }

        // The fire site's own stamp parts: a set of fires (count and ids), of the fire's own room for place answers and of
        // the whole lot for path answers (ReachMemo.cs RmFireSet).
        public static int FireSet(ulong[] ids)
        {
            if (ids == null) return 0;
            int h = ids.Length * 16777619;
            for (int i = 0; i < ids.Length; i++) h ^= (int)ids[i] ^ (int)(ids[i] >> 32);
            return h;
        }

        // A path answer (no path, a locked portal) depends on the whole lot's route state; the others on the target's place.
        public static bool PathType(int resultType) { return resultType == kNoPath || resultType == kPortalLocked; }

        // The table bound: a long session on many lots.
        public const int kMaxEntries = 4096;
    }
}
