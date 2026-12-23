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

        // reachmemopuddle's autonomy test. EA's Run sorts the valid puddles by squared distance from the Sim and plans only
        // the nearest kPuddlePicks; when none succeeds it returns false. So the test refuses (EA's own answer for "nothing to
        // splash in") when every puddle Run could plan is remembered: each one at or below the kPuddlePicks-th smallest
        // distance (ties kept: EA's sort is not stable, so any tied puddle may be among its picks). n = valid puddles.
        // (The first version asked for every valid puddle of the lot, which Run never plans past the third: 0 refusals in the
        // s2794 soak with 18 answers stored.)
        public const int kPuddlePicks = 3;
        public static bool PicksRemembered(float[] d2, bool[] known, int n)
        {
            if (d2 == null || known == null || n <= 0 || n > d2.Length || n > known.Length) return false;
            float[] sorted = new float[n];
            System.Array.Copy(d2, sorted, n);
            System.Array.Sort(sorted);
            float cut = sorted[System.Math.Min(kPuddlePicks, n) - 1];
            for (int i = 0; i < n; i++)
                if (!(d2[i] > cut) && !known[i]) return false;  // NaN counts as a pick
            return true;
        }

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

        // The memo's start key: rooms linked by portals (World.GetConnectedRooms, walked to the end) plan to the same goals,
        // so the key holds the smallest room id of the start room's group, not the room itself (s2794: Collins Sims failed
        // the same three roof puddles from rooms 3, 4 and 7, a new key each time). Over kMaxGroupRooms rooms, or with no
        // link list, the start room alone.
        public const int kMaxGroupRooms = 64;
        public delegate int[] RoomLinks(int room);
        public static int RoomGroup(int start, RoomLinks links)
        {
            if (links == null) return start;
            System.Collections.Generic.List<int> seen = new System.Collections.Generic.List<int>();
            seen.Add(start);
            int min = start;
            for (int i = 0; i < seen.Count; i++)
            {
                int[] next = links(seen[i]);
                if (next == null) continue;
                foreach (int r in next)
                {
                    if (seen.Contains(r)) continue;
                    if (seen.Count >= kMaxGroupRooms) return start;
                    seen.Add(r);
                    if (r < min) min = r;
                }
            }
            return min;
        }

        // The start key the sites use: the room alone off a lot or while any door of the lot is locked (a lock splits the
        // group for the Sims it keeps out; never assume past a player's lock), else its group.
        public static int StartGroup(int room, bool onLot, bool lotLocked, RoomLinks links)
        {
            return onLot && !lotLocked ? RoomGroup(room, links) : room;
        }

        // The table bound: a long session on many lots.
        public const int kMaxEntries = 4096;
    }
}
// mutant: ["household skipped without the hh switch","bool sw = probe ? on : (player ? on && onHh : on);","bool sw = on;"]
// mutant: ["hh switch alone acts","(player ? on && onHh : on)","(player ? onHh : on)"]
// mutant: ["no memo still skips","if (!memoHit) return kEa;",""]
// mutant: ["entry fresh one tick too long","nowMin - storedMin < ttlMinutes;","nowMin - storedMin <= ttlMinutes;"]
// mutant: ["absurd ttl accepted","|| ttlMinutes > 1440)","|| ttlMinutes > 14400)"]
// mutant: ["changed lot stamp ignored","return samePlace && sameStamp && nowMin","return samePlace && nowMin"]
// mutant: ["locked door shares the group","return onLot && !lotLocked ? RoomGroup","return onLot ? RoomGroup"]
// mutant: ["obstructed dish spot kept","kMaskDish = (1 << kNoDestination) | (1 << kNoPath)","kMaskDish = (1 << kNoDestination) | (1 << kAllObstructed) | (1 << kNoPath)"]
