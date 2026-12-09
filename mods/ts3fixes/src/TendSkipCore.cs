using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rule of tendskip / tendskiphh (TendSkip.cs, docs/891). Self-check: tools/selftest/tendskip.
    // One remembered failure per Sim: the run (the interaction instance that wraps the chores) and the object whose
    // route failed. A later route to the same object in the same run is skipped; another run, another object or a
    // route that reached the object forgets it.
    public sealed class TendSkipCore
    {
        public const int kGo = 1, kWould = 2, kExempt = 3;
        public const int kMaxRecs = 256;

        // hh is gated by the base switch: household and selected Sims only when both are on
        public static int Decide(bool on, bool hhOn, bool player)
        {
            if (!on) return kWould;
            if (player && !hhOn) return kExempt;
            return kGo;
        }

        struct Rec { public int Run; public ulong Obj; }
        readonly Dictionary<ulong, Rec> mRecs = new Dictionary<ulong, Rec>();

        public int Count { get { return mRecs.Count; } }
        public void Clear() { mRecs.Clear(); }

        // a final route failure of sim to obj inside run; false = not stored (no ids)
        public bool Failed(ulong sim, int run, ulong obj)
        {
            if (sim == 0 || run == 0 || obj == 0) return false;
            if (mRecs.Count >= kMaxRecs && !mRecs.ContainsKey(sim)) mRecs.Clear();  // bounded: runs are short, a full table is stale
            Rec r; r.Run = run; r.Obj = obj;
            mRecs[sim] = r;
            return true;
        }

        // true: sim already failed to reach obj in this run. A record of another run is dropped here.
        public bool Skip(ulong sim, int run, ulong obj)
        {
            Rec r;
            if (sim == 0 || !mRecs.TryGetValue(sim, out r)) return false;
            if (r.Run != run) { mRecs.Remove(sim); return false; }
            return r.Obj == obj && obj != 0;
        }

        // the route reached obj: a record for it is wrong now
        public void Reached(ulong sim, int run, ulong obj)
        {
            Rec r;
            if (sim != 0 && mRecs.TryGetValue(sim, out r) && r.Run == run && r.Obj == obj) mRecs.Remove(sim);
        }
    }
}
