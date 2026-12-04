using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;

namespace Ts3Fixes
{
    // Game-independent part of autmgrguard / autpairguard / autprof (AutGuard.cs, docs/938). No game types here.
    // Self-check: tools/selftest/autguard.

    // Pairs whose test threw, by reference (InteractionObjectPair overrides Equals and GetHashCode with the definition's
    // own, which is the per-pair work this memo avoids). Capped: a full memo adds nothing more (the pair is then scored and
    // caught again, as EA's local path would try it once more after a re-add).
    public sealed class ThrowMemo
    {
        sealed class RefEq : IEqualityComparer<object>
        {
            public static readonly RefEq Instance = new RefEq();
            public new bool Equals(object a, object b) { return ReferenceEquals(a, b); }
            public int GetHashCode(object o) { return RuntimeHelpers.GetHashCode(o); }
        }

        readonly Dictionary<object, int> mPairs = new Dictionary<object, int>(RefEq.Instance);
        readonly int mCap;

        public ThrowMemo(int cap) { mCap = cap; }

        public int Count { get { return mPairs.Count; } }
        public bool Contains(object pair) { return pair != null && mPairs.ContainsKey(pair); }
        public bool Remove(object pair) { return pair != null && mPairs.Remove(pair); }
        public void Clear() { mPairs.Clear(); }

        // how many times this object was hit, this one included; 0 when the memo is full and the object is new
        public int Hit(object o)
        {
            if (o == null) return 0;
            int n;
            if (mPairs.TryGetValue(o, out n)) { mPairs[o] = n + 1; return n + 1; }
            if (mPairs.Count >= mCap) return 0;
            mPairs[o] = 1;
            return 1;
        }

        // 1 added, 0 already in, -1 full (not added)
        public int Add(object pair)
        {
            if (pair == null) return -1;
            int n;
            if (mPairs.TryGetValue(pair, out n)) { mPairs[pair] = n + 1; return 0; }
            if (mPairs.Count >= mCap) return -1;
            mPairs[pair] = 1;
            return 1;
        }
    }

    // autpairguard (docs/938 §3): pairs whose test threw, per actor. Key = (actor, pair) by reference. EA's local loop removes a
    // throwing pair from the lot's map, so every Sim on the lot loses that interaction after one Sim's test threw (often an
    // actor-specific state: a missing buff, a null career); here only that actor skips it, the rest of the lot keeps it.
    // Capped; Prune drops entries whose actor or pair the caller says is gone.
    public delegate bool GoneTest(object actor, object pair);

    public sealed class PairMemo
    {
        struct Key
        {
            public readonly object A, P;
            public Key(object a, object p) { A = a; P = p; }
        }
        sealed class KeyEq : IEqualityComparer<Key>
        {
            public static readonly KeyEq Instance = new KeyEq();
            public bool Equals(Key x, Key y) { return ReferenceEquals(x.A, y.A) && ReferenceEquals(x.P, y.P); }
            public int GetHashCode(Key k) { return RuntimeHelpers.GetHashCode(k.A) * 31 + RuntimeHelpers.GetHashCode(k.P); }
        }

        readonly Dictionary<Key, int> mRows = new Dictionary<Key, int>(KeyEq.Instance);
        readonly int mCap;
        public PairMemo(int cap) { mCap = cap; }

        public int Count { get { return mRows.Count; } }
        public void Clear() { mRows.Clear(); }
        public bool Contains(object actor, object pair) { return actor != null && pair != null && mRows.ContainsKey(new Key(actor, pair)); }
        public bool Remove(object actor, object pair) { return actor != null && pair != null && mRows.Remove(new Key(actor, pair)); }

        // 1 added, 0 already in, -1 full or null (not added)
        public int Add(object actor, object pair)
        {
            if (actor == null || pair == null) return -1;
            Key k = new Key(actor, pair);
            int n;
            if (mRows.TryGetValue(k, out n)) { mRows[k] = n + 1; return 0; }
            if (mRows.Count >= mCap) return -1;
            mRows[k] = 1;
            return 1;
        }

        // drops every entry for which gone(actor, pair) is true; returns how many
        public int Prune(GoneTest gone)
        {
            List<Key> drop = null;
            foreach (Key k in mRows.Keys)
                if (gone(k.A, k.P)) { if (drop == null) drop = new List<Key>(); drop.Add(k); }
            if (drop == null) return 0;
            foreach (Key k in drop) mRows.Remove(k);
            return drop.Count;
        }
    }

    public static class AutGuardCore
    {
        // Who the pair guard covers: autpairguard = Sims that are not the player's (NPCs), autpairguardhh = household and
        // selected Sims too. Anyone else gets EA's path unchanged (the exception goes on to EA's own handling).
        public static bool PairGuarded(bool on, bool hhOn, bool playerSim)
        {
            if (!on) return false;
            return !playerSim || hhOn;
        }

        // taskloopguard (docs/938 §6): what a service loop does after its n-th caught exception (n >= 1; 0 = memo full, give
        // up): sleep this many sim-minutes and run the loop again (1, 2, 4 ... 60), or -1 = give up (EA's end of
        // the task) after kTaskLoopMaxThrows, so a loop that throws on every pass costs at most that many restarts.
        public const int kTaskLoopMaxThrows = 10;
        public static int TaskLoopSleepMinutes(int n)
        {
            if (n <= 0 || n > kTaskLoopMaxThrows) return -1;
            int m = 1 << Math.Min(n - 1, 6);
            return m > 60 ? 60 : m;
        }

        // Search time buckets (us): < 1, 1-2, 2-5, 5-10, 10-16, 16-50, >= 50 ms
        public const int kBuckets = 7;
        public static int Bucket(long us)
        {
            return us < 1000 ? 0 : us < 2000 ? 1 : us < 5000 ? 2 : us < 10000 ? 3 : us < 16000 ? 4 : us < 50000 ? 5 : 6;
        }

        // Cost per definition type and pick histogram: string -> (count, sum)
        public sealed class Tally
        {
            readonly Dictionary<string, long[]> mRows = new Dictionary<string, long[]>();
            readonly int mCap;
            public Tally(int cap) { mCap = cap; }
            public int Count { get { return mRows.Count; } }
            public void Clear() { mRows.Clear(); }

            public void Add(string key, long v)
            {
                if (key == null) key = "?";
                long[] r;
                if (!mRows.TryGetValue(key, out r))
                {
                    if (mRows.Count >= mCap) key = "(other)";
                    if (!mRows.TryGetValue(key, out r)) { r = new long[2]; mRows[key] = r; }
                }
                r[0]++;
                r[1] += v;
            }

            public long CountOf(string key) { long[] r; return mRows.TryGetValue(key, out r) ? r[0] : 0; }

            // rows sorted by sum (bySum) or count, largest first, at most top; "prefix key count sum" per line
            public void Dump(StringBuilder b, string prefix, bool bySum, int top)
            {
                List<KeyValuePair<string, long[]>> rows = new List<KeyValuePair<string, long[]>>(mRows);
                int col = bySum ? 1 : 0;
                rows.Sort(delegate (KeyValuePair<string, long[]> x, KeyValuePair<string, long[]> y)
                {
                    int c = y.Value[col].CompareTo(x.Value[col]);
                    return c != 0 ? c : string.CompareOrdinal(x.Key, y.Key);
                });
                for (int i = 0; i < rows.Count && i < top; i++)
                    b.Append(prefix).Append(' ').Append(rows[i].Key).Append(' ').Append(rows[i].Value[0]).Append(' ').Append(rows[i].Value[1]).Append('\n');
            }
        }

        // Total variation distance between two count histograms (0 = same distribution, 1 = disjoint); offline compare of
        // the household pick histograms of two arms (tools/harness/autprof-compare.ts does the same on the dumps).
        public static double Tvd(Dictionary<string, long> a, Dictionary<string, long> b)
        {
            double na = 0, nb = 0;
            foreach (long v in a.Values) na += v;
            foreach (long v in b.Values) nb += v;
            if (na <= 0 || nb <= 0) return na == nb ? 0 : 1;
            Dictionary<string, bool> keys = new Dictionary<string, bool>();
            foreach (string k in a.Keys) keys[k] = true;
            foreach (string k in b.Keys) keys[k] = true;
            double d = 0;
            foreach (string k in keys.Keys)
            {
                long x, y;
                a.TryGetValue(k, out x);
                b.TryGetValue(k, out y);
                d += Math.Abs(x / na - y / nb);
            }
            return d / 2;
        }
    }
}
