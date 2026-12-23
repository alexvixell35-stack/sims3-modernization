using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rule of rolecutagain (RoleCut.cs, docs/12130). Self-check: tools/selftest/rolecut.
    public sealed class RoleCutMemo
    {
        // our numbers: a second plan right behind the cut (seen 0-87 ms after it) is not the role's next try; the longer limit
        // goes to one plan per Sim in 6 sim-hours; at most 512 Sims are kept
        public const int kNextTryMs = 1500, kMaxSims = 512;
        readonly long mWindow;  // 6 sim-hours in sim ticks
        struct E { public ulong Lot; public long CutTick, UsedTick; public int CutMs; public bool Pending, Used; }
        readonly Dictionary<ulong, E> mSims = new Dictionary<ulong, E>();

        public RoleCutMemo(long windowTicks) { mWindow = windowTicks; }
        public int Count { get { return mSims.Count; } }
        public void Clear() { mSims.Clear(); }

        // inside the window; a clock that went back (another save loaded) is outside
        // mutant: ["clock back ignored","now >= then && now - then < window","now - then < window"]
        public static bool Within(long now, long then, long window) { return now >= then && now - then < window; }

        // a cut plan to the Sim's workplace that nothing recovered; false = not kept
        public bool Cut(ulong sim, ulong lot, long tick, int ms)
        {
            E e;
            if (!mSims.TryGetValue(sim, out e))
            {
                if (mSims.Count >= kMaxSims) Drop(tick);
                if (mSims.Count >= kMaxSims) return false;
                e = new E();
            }
            if (e.Used && !Within(tick, e.UsedTick, mWindow)) e.Used = false;
            e.Lot = lot; e.CutTick = tick; e.CutMs = ms; e.Pending = true;
            mSims[sim] = e;
            return !e.Used;
        }

        // may this plan to `lot` run with the longer limit? true uses it up
        // mutant: ["other lot too","!e.Pending || e.Lot != lot","!e.Pending"]
        // mutant: ["window ignored","if (e.Used && Within(tick, e.UsedTick, mWindow)) return false;",""]
        // mutant: ["follow-up plan too","unchecked(ms - e.CutMs) < kNextTryMs","false"]
        public bool Take(ulong sim, ulong lot, long tick, int ms)
        {
            E e;
            if (!mSims.TryGetValue(sim, out e) || !e.Pending || e.Lot != lot) return false;
            if (!Within(tick, e.CutTick, mWindow)) { mSims.Remove(sim); return false; }
            if (e.Used && Within(tick, e.UsedTick, mWindow)) return false;
            if (unchecked(ms - e.CutMs) < kNextTryMs) return false;
            e.Used = true; e.UsedTick = tick; e.Pending = false;
            mSims[sim] = e;
            return true;
        }

        void Drop(long tick)
        {
            List<ulong> old = new List<ulong>();
            foreach (KeyValuePair<ulong, E> kv in mSims)
                if (!Within(tick, kv.Value.CutTick, mWindow) && !(kv.Value.Used && Within(tick, kv.Value.UsedTick, mWindow))) old.Add(kv.Key);
            foreach (ulong k in old) mSims.Remove(k);
        }
    }
}
