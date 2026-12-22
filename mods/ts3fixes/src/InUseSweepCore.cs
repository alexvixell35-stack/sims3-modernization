using System.Collections.Generic;

namespace Ts3Fixes
{
    // Rules of inusesweep (docs/961), no game types, so tools/selftest/inusesweep checks them offline.
    //
    // A hold is one Sim on one object: an entry in the object's use list (GameObject.mActorsUsingMe) or the Sim named by
    // one of the object's parts (PartData.ContainedSim, seats and beds). A hold is "orphaned" when its Sim is alive but
    // nothing it is doing refers to the object (no queued, running or transition interaction on it, not its posture
    // container, not carried, not in its inventory). The sweep marks an orphaned hold at one pass and releases it at a
    // later pass only when it is still orphaned, at least kInUseSweepMinutes have passed, and the Sim's head interaction
    // is a different one (or none): the interaction that took the hold has ended, so EA's own release cannot come any more.
    public static class InUseSweepCore
    {
        public const int kKeep = 0, kMark = 1, kWait = 2, kRelease = 3, kWould = 4, kExempt = 5;
        public static readonly string[] kNames = { "keep", "mark", "wait", "release", "would", "exempt" };

        public const int kUseList = 0, kPart = 1;

        // One hold at one pass.
        //   busy        the holder refers to the object now (see the game side's busy test)
        //   marked      the hold was marked orphaned at an earlier pass and not seen busy since
        //   sameHead    the holder's head interaction is the one it had when the hold was marked (both none counts as different:
        //               an idle Sim has nothing left that could release it)
        //   minutes     sim-minutes since the mark; NaN or negative (clock went back, new load) counts as not yet
        //   scope       HhSharedCore.Scope answer for the holder (kGo act, kWould count only, kExempt never)
        public static int Decide(bool busy, bool marked, bool sameHead, float minutes, float minMinutes, int scope)
        {
            if (busy) return kKeep;
            if (!marked) return kMark;
            if (sameHead) return kWait;
            if (!(minutes >= minMinutes)) return kWait;  // NaN-safe
            if (scope == HhSharedCore.kGo) return kRelease;
            if (scope == HhSharedCore.kExempt) return kExempt;
            return kWould;
        }

        // Head interaction ids as the mark keeps them: 0 = none. Two "none" are not the same head.
        public static bool SameHead(ulong markedHead, ulong head) { return markedHead != 0 && markedHead == head; }

        public static float MinMinutes(float tunable) { return tunable >= 1f ? tunable : 1f; }  // NaN, 0 and negatives: one minute

        // Marks of orphaned holds, keyed by object, Sim and kind (use list or part). Entries not seen orphaned at a pass are
        // dropped at its end (Sweep), so the table only holds what the last pass saw; capped so a broken world cannot grow it.
        public sealed class Marks
        {
            public struct Mark { public ulong Head; public float At; public int Pass; }
            struct Key
            {
                public ulong Obj, Sim; public int Kind;
                public override int GetHashCode() { return Obj.GetHashCode() ^ (Sim.GetHashCode() * 31) ^ Kind; }
                public override bool Equals(object o) { if (!(o is Key)) return false; Key k = (Key)o; return k.Obj == Obj && k.Sim == Sim && k.Kind == Kind; }
            }
            readonly Dictionary<Key, Mark> mMarks = new Dictionary<Key, Mark>();
            public int Cap = 4096, Overflows, High;
            int mPass;

            public int Count { get { return mMarks.Count; } }

            public void BeginPass() { mPass++; }

            // An orphaned hold seen now. Returns true with the old mark when it was marked before (and keeps the old one);
            // else stores a new mark and returns false.
            public bool Seen(ulong obj, ulong sim, int kind, ulong head, float now, out Mark old)
            {
                Key k; k.Obj = obj; k.Sim = sim; k.Kind = kind;
                if (mMarks.TryGetValue(k, out old))
                {
                    old.Pass = mPass;
                    mMarks[k] = old;
                    return true;
                }
                if (mMarks.Count >= Cap) { mMarks.Clear(); Overflows++; }
                Mark m; m.Head = head; m.At = now; m.Pass = mPass;
                mMarks[k] = m;
                if (mMarks.Count > High) High = mMarks.Count;
                return false;
            }

            // A hold released (by us or by the game) or found busy: its mark goes.
            public void Forget(ulong obj, ulong sim, int kind) { Key k; k.Obj = obj; k.Sim = sim; k.Kind = kind; mMarks.Remove(k); }

            // End of a complete pass: marks not seen orphaned in it are dropped. Returns how many.
            public int Sweep()
            {
                List<Key> drop = null;
                foreach (KeyValuePair<Key, Mark> kv in mMarks)
                    if (kv.Value.Pass != mPass) { if (drop == null) drop = new List<Key>(); drop.Add(kv.Key); }
                if (drop == null) return 0;
                foreach (Key k in drop) mMarks.Remove(k);
                return drop.Count;
            }

            public void Clear() { mMarks.Clear(); }
        }
    }
}
