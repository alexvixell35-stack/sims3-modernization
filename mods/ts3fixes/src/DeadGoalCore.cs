using System.Collections.Generic;

namespace Ts3Fixes
{
    // deadgoal's memo (DeadGoal.cs), game-independent (tools/selftest/deadgoal): goal lot -> the starts whose plan to it failed
    // with an empty path, per route options and age/species flags. A start is a lot id, or a 32 m street cell (DeadGoal.cs).
    // Answer: this start failed within kWindowMs, or kAnyStarts different starts did (the goal is out of reach from anywhere).
    // A whole-lot goal (cell != 0 at Remember: the 4 m cell of the failed goal point) answers only once failures at two
    // different cells of that lot are in: EA's lot routes fall back from one spot to others (GoHome: PlanRouteIntoLot's door
    // or mailbox, then PlanToLot's entry points), and one unreachable spot (a fenced front door) is not an unreachable lot.
    public sealed class DeadGoalCore
    {
        public const int kWindowMs = 120000, kMaxGoals = 128, kMaxStarts = 4, kMinMs = 100, kAnyStarts = 3;

        sealed class E
        {
            public ulong Goal, Opts;
            public uint Ags;
            public readonly ulong[] Starts = new ulong[kMaxStarts];
            public readonly int[] At = new int[kMaxStarts];
            public int N, Ms;
            public object Result;
            public ulong Cell;          // whole-lot goal: the first failed cell (0 = a cell goal)
            public bool Spread;         // whole-lot goal: a second, different cell failed too (kept for the entry's life)
        }

        readonly Dictionary<ulong, List<E>> mGoals = new Dictionary<ulong, List<E>>();

        public int Count { get { return mGoals.Count; } }

        static bool Fresh(int now, int at) { int d = unchecked(now - at); return d >= 0 && d < kWindowMs; }

        // a failed plan worth remembering: an empty path to a real lot that cost a real search
        public static bool Worth(bool noPath, ulong goalLot, int ms) { return noPath && goalLot != 0 && ms >= kMinMs; }

        E Find(ulong goal, ulong opts, uint ags, bool add)
        {
            List<E> l;
            if (!mGoals.TryGetValue(goal, out l))
            {
                if (!add) return null;
                if (mGoals.Count >= kMaxGoals) mGoals.Clear();  // bounded; a dropped goal is simply planned again
                l = new List<E>();
                mGoals[goal] = l;
            }
            foreach (E x in l) if (x.Opts == opts && x.Ags == ags) return x;
            if (!add) return null;
            if (l.Count >= 4) l.RemoveAt(0);
            E e = new E { Goal = goal, Opts = opts, Ags = ags };
            l.Add(e);
            return e;
        }

        public void Remember(ulong goal, ulong start, ulong opts, uint ags, int now, int ms, object result, ulong cell = 0)
        {
            E e = Find(goal, opts, ags, true);
            if (cell != 0) { if (e.Cell == 0) e.Cell = cell; else if (e.Cell != cell) e.Spread = true; }
            int slot = -1;
            for (int i = 0; i < e.N; i++) if (e.Starts[i] == start) { slot = i; break; }
            if (slot < 0)
            {
                if (e.N < kMaxStarts) slot = e.N++;
                else { slot = 0; for (int i = 1; i < e.N; i++) if (unchecked(e.At[i] - e.At[slot]) < 0) slot = i; }
            }
            e.Starts[slot] = start;
            e.At[slot] = now;
            e.Ms = ms;
            e.Result = result;
        }

        public bool Answer(ulong goal, ulong start, ulong opts, uint ags, int now, out object result, out int ms, out bool anyStart)
        {
            result = null; ms = 0; anyStart = false;
            E e = Find(goal, opts, ags, false);
            if (e == null || (e.Cell != 0 && !e.Spread)) return false;
            int fresh = 0;
            bool mine = false;
            for (int i = 0; i < e.N; i++)
                if (Fresh(now, e.At[i])) { fresh++; if (e.Starts[i] == start) mine = true; }
            if (!mine && fresh < kAnyStarts) return false;
            anyStart = !mine;
            result = e.Result;
            ms = e.Ms;
            return true;
        }
    }
}
