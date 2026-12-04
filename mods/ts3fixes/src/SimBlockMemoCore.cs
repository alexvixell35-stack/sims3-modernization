namespace Ts3Fixes
{
    // Game-independent rules of simblockmemo and replanmemo (SimBlockMemo.cs, docs/977 §2 and §7). Offline self-check:
    // tools/selftest/simblockmemo.
    //
    // A route whose plan failed is planned again and again by the same caller: each cycle of the game's stand-and-wait (one
    // wait animation, about 3.7 sim-min), its forced first replan, a retry loop. When nothing the plan reads has changed
    // since the last real plan, it fails the same way again. The memo answers such a repeat with the route's own failed
    // result, at most kMaxSkips times in a row and within kMaxAgeMin of the last real plan.
    //   simblockmemo: routes with "blocked by people" set (the Sim-avoidance replans); "nothing changed" = the scene hash (the
    //                 walker, the goal, every Sim within kSceneRadiusM of either) and the route signature.
    //   replanmemo:   every other failed Replan (no blocker named, an object, a wall); the same tests, plus no world change
    //                 near the walker or the goal (Changes below: an object placed or removed, a door's lock, build/buy).
    // A people-blocked memo uses the change log too, so a door that opens is never answered past.
    public static class SimBlockMemoCore
    {
        public const float kCellM = 0.05f;      // position grid of the scene hash: a Sim that stands still stays in its cell
        public const float kSceneRadiusM = 6f;  // Sims and world changes within this distance of the walker or of the goal count

        public sealed class Entry
        {
            public object Route;     // the route object (the same ask: the caller replans its route in place)
            public bool People;      // "blocked by people" was set at the real plan (simblockmemo; else replanmemo)
            public int ResultType;   // the failed RoutePlanResultType of the last real plan
            public ulong Blocker;    // its blocker object id (0 = none named)
            public long Scene;       // scene hash at that plan
            public long Sig;         // route signature at that plan (options, destination fields, ignore list)
            public uint Epoch;       // world change log epoch at that plan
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

        // ordered mix for the route signature (option bits, destination point and object, ignore list)
        public static long Step(long h, long v)
        {
            unchecked { return (long)(((ulong)h ^ (ulong)v) * 0x100000001B3UL + 0x9E3779B97F4A7C15UL); }
        }

        public const int kNo = 0, kAnswer = 1, kCapped = 2, kChanged = 3, kOld = 4, kWorld = 5;

        // May this ask be answered from the memo? routeFailed / curType / curBlocker: the route's result right now (nobody
        // planned it in between when it still holds the remembered failure). worldNear: the change log has a change near the
        // walker or the goal since e.Epoch (Changes.Near).
        public static int Decide(Entry e, object route, bool people, bool routeFailed, int curType, ulong curBlocker, long scene, long sig,
            bool worldNear, float ageMin, int maxSkips, float maxAgeMin)
        {
            if (e == null || route == null || !routeFailed) return kNo;
            if (!object.ReferenceEquals(e.Route, route) || e.People != people || e.ResultType != curType || e.Blocker != curBlocker) return kNo;
            if (!(ageMin >= 0f) || ageMin > maxAgeMin) return kOld;  // ageMin: sim-minutes since the real plan (NaN or a clock that went back: plan)
            if (e.Scene != scene || e.Sig != sig) return kChanged;
            if (worldNear) return kWorld;
            if (e.Skips >= maxSkips) return kCapped;
            return kAnswer;
        }

        // Remember a real plan's failure (a success forgets: returns null).
        public static Entry Note(Entry e, object route, bool people, bool failed, int type, ulong blocker, long scene, long sig, uint epoch, int ms)
        {
            if (!failed || route == null) return null;
            if (e == null) e = new Entry();
            e.Route = route; e.People = people; e.ResultType = type; e.Blocker = blocker; e.Scene = scene; e.Sig = sig; e.Epoch = epoch;
            e.Skips = 0; e.Ms = ms;
            return e;
        }

        // World changes a plan can see that the scene hash does not: objects placed or removed, door locks, build/buy edits.
        // A ring of the last kRing changes with their place (or none = anywhere: build/buy exit, a lot-wide door rule).
        public sealed class Changes
        {
            public const int kRing = 64;
            readonly uint[] mEpoch = new uint[kRing];
            readonly float[] mX = new float[kRing], mZ = new float[kRing];
            readonly bool[] mKnown = new bool[kRing];
            uint mNow;

            public uint Epoch { get { return mNow; } }

            public void At(float x, float z)
            {
                if (float.IsNaN(x) || float.IsNaN(z) || float.IsInfinity(x) || float.IsInfinity(z)) { Anywhere(); return; }
                int i = (int)(++mNow % kRing);
                mEpoch[i] = mNow; mX[i] = x; mZ[i] = z; mKnown[i] = true;
            }

            public void Anywhere()
            {
                int i = (int)(++mNow % kRing);
                mEpoch[i] = mNow; mKnown[i] = false;
            }

            // Any change since `since` within r of a or of b (b optional)? More changes than the ring holds: yes.
            public bool Near(uint since, float ax, float az, bool hasB, float bx, float bz, float r)
            {
                if (mNow == since) return false;
                if (unchecked(mNow - since) >= kRing) return true;
                float r2 = r * r;
                for (uint k = unchecked(since + 1); ; k = unchecked(k + 1))
                {
                    int i = (int)(k % kRing);
                    if (mEpoch[i] != k || !mKnown[i]) return true;
                    float dx = mX[i] - ax, dz = mZ[i] - az;
                    if (dx * dx + dz * dz <= r2) return true;
                    if (hasB) { dx = mX[i] - bx; dz = mZ[i] - bz; if (dx * dx + dz * dz <= r2) return true; }
                    if (k == mNow) return false;
                }
            }
        }
    }
}
