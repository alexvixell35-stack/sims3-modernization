namespace Ts3Fixes
{
    // Game-independent rules of simblockmemo (SimBlockMemo.cs, docs/977 §2). Offline self-check: tools/selftest/simblockmemo.
    //
    // A route that failed with "blocked by people" set is planned again each cycle of the game's stand-and-wait (one wait
    // animation, about 3.7 sim-min). When nothing a people-blocked plan reads has moved since the last real plan (the
    // walker, the goal, every Sim near either), the plan fails the same way again. The memo answers such a repeat with the
    // route's own failed result, at most kMaxSkips times in a row and within kMaxAgeMin of the last real plan, so a change the
    // scene hash cannot see (a door, an object) is planned for at the next real plan at the latest.
    public static class SimBlockMemoCore
    {
        public const float kCellM = 0.05f;      // position grid of the scene hash: a Sim that stands still stays in its cell
        public const float kSceneRadiusM = 6f;  // Sims within this distance of the walker or of the goal are part of the scene

        public sealed class Entry
        {
            public object Route;     // the route object (the same ask: the wait replans its interrupted path in place)
            public int ResultType;   // the failed RoutePlanResultType of the last real plan
            public ulong Blocker;    // its blocker object id (0 = none named)
            public long Scene;       // scene hash at that plan
            public int Skips;        // answers given since that plan
            public int Ms;           // real ms the last real plan took (what an answer saves)
        }

        // one position into the hash (order-free: callers add the mixes of all Sims)
        public static long Mix(ulong id, float x, float y, float z)
        {
            unchecked
            {
                ulong h = id * 0x9E3779B97F4A7C15UL;
                h ^= (ulong)Cell(x) * 0x632BE59BD9B4E019UL;
                h = (h << 13) | (h >> 51);
                h ^= (ulong)Cell(y) * 0x85EBCA77C2B2AE63UL;
                h = (h << 17) | (h >> 47);
                h ^= (ulong)Cell(z) * 0xC2B2AE3D27D4EB4FUL;
                return (long)(h * 0x165667B19E3779F9UL);
            }
        }

        public static long Cell(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return long.MinValue;
            return (long)System.Math.Floor(v / kCellM);
        }

        public const int kNo = 0, kAnswer = 1, kCapped = 2, kChanged = 3, kOld = 4;

        // May this ask be answered from the memo? routeFailed / curType / curBlocker: the route's result right now (nobody
        // planned it in between when it still holds the remembered failure).
        public static int Decide(Entry e, object route, bool peopleBlocked, bool routeFailed, int curType, ulong curBlocker, long scene, float ageMin, int maxSkips, float maxAgeMin)
        {
            if (e == null || route == null || !peopleBlocked || !routeFailed) return kNo;
            if (!object.ReferenceEquals(e.Route, route) || e.ResultType != curType || e.Blocker != curBlocker) return kNo;
            if (!(ageMin >= 0f) || ageMin > maxAgeMin) return kOld;  // ageMin: sim-minutes since the real plan (NaN or a clock that went back: plan)
            if (e.Scene != scene) return kChanged;
            if (e.Skips >= maxSkips) return kCapped;
            return kAnswer;
        }

        // Remember a real plan's failure (a success or a plan without "blocked by people" forgets: returns null).
        public static Entry Note(Entry e, object route, bool peopleBlocked, bool failed, int type, ulong blocker, long scene, int ms)
        {
            if (!peopleBlocked || !failed || route == null) return null;
            if (e == null) e = new Entry();
            e.Route = route; e.ResultType = type; e.Blocker = blocker; e.Scene = scene; e.Skips = 0; e.Ms = ms;
            return e;
        }
    }
}
