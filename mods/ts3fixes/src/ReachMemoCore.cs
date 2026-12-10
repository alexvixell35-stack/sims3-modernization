namespace Ts3Fixes
{
    // Game-independent rules of the shared reach memo (ReachMemo.cs, docs/721): windowreachmemo / windowreachmemohh
    // (WindowReachMemo.cs, docs/714) and reachmemofire / reachmemofirehh. Self-check: tools/selftest/reachmemo.
    public static class ReachMemoCore
    {
        public const int kEa = 0, kWould = 1, kSkip = 2;

        // RoutePlanResultType values (ScriptCore): the failures that say something about the place, not about a moment.
        public const int kNoDestination = 10, kAllObstructed = 15, kNoPath = 16, kPortalLocked = 18;
        // What each site keeps. Windows: only "no destination" (the window's outdoor ring, docs/714). Fires: also the
        // router's path answers (no path, a locked portal), which the stamp ties to the lot's portals and fires.
        public const int kMaskWindow = 1 << kNoDestination;
        public const int kMaskFire = (1 << kNoDestination) | (1 << kAllObstructed) | (1 << kNoPath) | (1 << kPortalLocked);

        // One verdict per planning call. memoHit: a fresh entry for this target, router and side. probe: the call only
        // probes (no Sim acts on its answer); player: the router is a household or selected Sim acting on its own.
        // on / onHh: the site's two switches (onHh needs on).
        public static int Decide(bool memoHit, bool probe, bool player, bool on, bool onHh)
        {
            if (!memoHit) return kEa;
            bool sw = probe ? on : (player ? on && onHh : on);
            return sw ? kSkip : kWould;
        }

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
