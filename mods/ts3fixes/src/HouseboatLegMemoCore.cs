using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rule of houseboatlegmemo (HouseboatLegMemo.cs, docs/853 §2). Self-check: tools/selftest/houseboatlegmemo.
    // One entry per router (Sim or boat object id): the start and goal of its last no-path boat-leg plan, the sim-tick window it
    // stands for and the plan's ms. A plan is answered only from the same start and goal (each within kNearM) inside the window.
    public sealed class HouseboatLegMemoCore
    {
        public const float kNearM = 0.5f;
        public const int kMax = 64;

        public struct Entry
        {
            public float Sx, Sy, Sz, Gx, Gy, Gz;
            public long From, Until;
            public int Ms;
        }

        // The leg's planning mode is part of the key: a boat-mode leg and a gangway (land) leg of one router with the same
        // start and goal are different searches (review 12-11 M3). Kept beside the entry (mKind): Entry is a local of the
        // released HlmPre and keeps its layout. 0 = the old overloads.
        public const int kBoatLeg = 1, kGangwayLeg = 2;

        // A leg with no goal (0,0,0 stands for "no approximate destination") is never recorded or answered: two different
        // goal-less legs of one router from one start would answer each other.
        public static bool GoalKnown(float gx, float gy, float gz) { return gx != 0f || gy != 0f || gz != 0f; }

        readonly Dictionary<ulong, Entry> mMap = new Dictionary<ulong, Entry>();
        readonly Dictionary<ulong, int> mKind = new Dictionary<ulong, int>();  // same keys as mMap

        public int Count { get { return mMap.Count; } }

        static bool Near(float ax, float ay, float az, float bx, float by, float bz)
        {
            float dx = ax - bx, dy = ay - by, dz = az - bz;
            return dx * dx + dy * dy + dz * dz <= kNearM * kNearM;
        }

        // true = this plan (router id, start, goal) at sim tick now repeats a recorded no-path plan; e = that entry.
        // An entry out of its window (expired, or a clock that went back: another save) is dropped here.
        public bool Hit(ulong id, float sx, float sy, float sz, float gx, float gy, float gz, long now, out Entry e)
        {
            return Hit(id, sx, sy, sz, gx, gy, gz, now, 0, out e);
        }

        public bool Hit(ulong id, float sx, float sy, float sz, float gx, float gy, float gz, long now, int kind, out Entry e)
        {
            if (!mMap.TryGetValue(id, out e)) return false;
            if (now < e.From || now >= e.Until) { mMap.Remove(id); mKind.Remove(id); return false; }
            return mKind[id] == kind && Near(sx, sy, sz, e.Sx, e.Sy, e.Sz) && Near(gx, gy, gz, e.Gx, e.Gy, e.Gz);
        }

        // a plan that ran and found no path (no Sim or vehicle blocker): its entry, replacing the router's older one.
        // A full table drops its expired entries first, then everything (bounded, no per-call scan otherwise).
        public void Record(ulong id, float sx, float sy, float sz, float gx, float gy, float gz, long now, long lifeTicks, int ms)
        {
            Record(id, sx, sy, sz, gx, gy, gz, now, lifeTicks, ms, 0);
        }

        public void Record(ulong id, float sx, float sy, float sz, float gx, float gy, float gz, long now, long lifeTicks, int ms, int kind)
        {
            if (lifeTicks <= 0) return;
            if (mMap.Count >= kMax && !mMap.ContainsKey(id))
            {
                List<ulong> old = new List<ulong>();
                foreach (KeyValuePair<ulong, Entry> kv in mMap)
                    if (now < kv.Value.From || now >= kv.Value.Until) old.Add(kv.Key);
                for (int i = 0; i < old.Count; i++) { mMap.Remove(old[i]); mKind.Remove(old[i]); }
                if (mMap.Count >= kMax) Clear();
            }
            Entry e = new Entry();
            e.Sx = sx; e.Sy = sy; e.Sz = sz; e.Gx = gx; e.Gy = gy; e.Gz = gz;
            e.From = now; e.Until = now + lifeTicks; e.Ms = ms;
            mMap[id] = e;
            mKind[id] = kind;
        }

        public void Clear() { mMap.Clear(); mKind.Clear(); }
    }
}
