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
            public bool Cut;  // houseboatlegcut (docs/702): the plan was cut by the unseen-NPC plan deadline, not searched to the end
            public int Kind;  // kBoatLeg / kGangwayLeg: the planning mode the failure was found in (0 = the old overloads)
        }

        // The leg's planning mode is part of the key: a boat-mode leg and a gangway (land) leg of one router with the same
        // start and goal are different searches (review 12-11 M3).
        public const int kBoatLeg = 1, kGangwayLeg = 2;

        // A leg with no goal (0,0,0 stands for "no approximate destination") is never recorded or answered: two different
        // goal-less legs of one router from one start would answer each other.
        public static bool GoalKnown(float gx, float gy, float gz) { return gx != 0f || gy != 0f || gz != 0f; }

        // docs/702 houseboatlegcut: what HlmPost does with a kind-2 houseboat leg that ran (not answered).
        public const int kSkip = 0, kRecord = 1, kRecordCut = 2, kSkipCut = 3;

        // noPath = FailedBecauseNoPathToDestination; cut = the unseen-NPC deadline cut it (UfLast.Cut, a cut plan returns no path);
        // blocked = a Sim or vehicle blocked it (can clear by waiting: never recorded); cutOn = houseboatlegcut is on.
        // kSkipCut = a cut no-path leg left unrecorded with the switch off (counted, so the off arm shows the bucket).
        public static int Decide(bool noPath, bool cut, bool blocked, bool cutOn)
        {
            if (!noPath || blocked) return kSkip;
            if (!cut) return kRecord;
            return cutOn ? kRecordCut : kSkipCut;
        }

        readonly Dictionary<ulong, Entry> mMap = new Dictionary<ulong, Entry>();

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
            if (now < e.From || now >= e.Until) { mMap.Remove(id); return false; }
            return e.Kind == kind && Near(sx, sy, sz, e.Sx, e.Sy, e.Sz) && Near(gx, gy, gz, e.Gx, e.Gy, e.Gz);
        }

        // a plan that ran and found no path (no Sim or vehicle blocker): its entry, replacing the router's older one.
        // A full table drops its expired entries first, then everything (bounded, no per-call scan otherwise).
        public void Record(ulong id, float sx, float sy, float sz, float gx, float gy, float gz, long now, long lifeTicks, int ms)
        {
            Record(id, sx, sy, sz, gx, gy, gz, now, lifeTicks, ms, false);
        }

        public void Record(ulong id, float sx, float sy, float sz, float gx, float gy, float gz, long now, long lifeTicks, int ms, bool cut)
        {
            Record(id, sx, sy, sz, gx, gy, gz, now, lifeTicks, ms, cut, 0);
        }

        public void Record(ulong id, float sx, float sy, float sz, float gx, float gy, float gz, long now, long lifeTicks, int ms, bool cut, int kind)
        {
            if (lifeTicks <= 0) return;
            if (mMap.Count >= kMax && !mMap.ContainsKey(id))
            {
                List<ulong> old = new List<ulong>();
                foreach (KeyValuePair<ulong, Entry> kv in mMap)
                    if (now < kv.Value.From || now >= kv.Value.Until) old.Add(kv.Key);
                for (int i = 0; i < old.Count; i++) mMap.Remove(old[i]);
                if (mMap.Count >= kMax) mMap.Clear();
            }
            Entry e = new Entry();
            e.Sx = sx; e.Sy = sy; e.Sz = sz; e.Gx = gx; e.Gy = gy; e.Gz = gz;
            e.From = now; e.Until = now + lifeTicks; e.Ms = ms; e.Cut = cut; e.Kind = kind;
            mMap[id] = e;
        }

        public void Clear() { mMap.Clear(); }
    }
}
