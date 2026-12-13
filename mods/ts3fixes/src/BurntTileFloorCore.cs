using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent memo of BurntTileFloor.cs (burnttilefloor, docs/277 §8.4), checked offline by tools/selftest/burnttilefloor.
    //
    // A tile is hidden only after two NoDestination failures of non-household Sims at least kGapHours apart (one failure can
    // be a temporary blocker: a Sim standing there, an object briefly in the way), for kHideHours, and only from non-household
    // Sims. A first failure with no second one within kPendHours is forgotten. Times are sim-hours.
    // mutant: ["household teaches", "if (household) return kSkip;", ""]
    // mutant: ["household Sim loses the tile", "if (household) return false;", ""]
    // mutant: ["one failure hides", "if (now - r.First < kGapHours) return kPending;", ""]
    // mutant: ["gap boundary", "now - r.First < kGapHours", "now - r.First <= kGapHours"]
    // mutant: ["no lot cap", "if (m.Count >= kMaxPerLot) return kFull;", ""]
    // mutant: ["pending hides", "return r.Hidden >= 0f;", "return true;"]
    // mutant: ["hidden for ever", "now - r.Hidden >= kHideHours", "false"]
    // mutant: ["pending kept for ever", "now - r.First >= kPendHours", "false"]
    // mutant: ["clock going back ignored", "if (now < r.First) return true;", ""]
    // mutant: ["forget all forgets nothing", "if (lot == 0) mLots.Clear(); else", ""]
    // mutant: ["stale record teaches", "&& Stale(r, now)) { m.Remove(key); r = null; }", "&& false) { m.Remove(key); r = null; }"]
    public sealed class BtMemo
    {
        public const float kGapHours = 1f, kPendHours = 24f, kHideHours = 6f;
        public const int kPending = 0, kLearned = 1, kRepeat = 2, kSkip = 3, kFull = 4;
        public const int kMaxPerLot = 256;

        sealed class Rec { public float First, Hidden = -1f; }
        readonly Dictionary<ulong, Dictionary<int, Rec>> mLots = new Dictionary<ulong, Dictionary<int, Rec>>();

        public int Count { get { return mLots.Count; } }
        public bool HasLot(ulong lot) { return mLots.ContainsKey(lot); }

        // a NoDestination failure on tile key of lot; household = the planning Sim is household (or unknown) scope: never learned from
        public int Fail(ulong lot, int key, float now, bool household)
        {
            if (household) return kSkip;
            Dictionary<int, Rec> m;
            if (!mLots.TryGetValue(lot, out m)) mLots[lot] = m = new Dictionary<int, Rec>();
            Rec r;
            if (m.TryGetValue(key, out r) && Stale(r, now)) { m.Remove(key); r = null; }
            if (r == null)
            {
                if (m.Count >= kMaxPerLot) return kFull;  // a lot with more failing tiles than that keeps EA's behaviour for the rest
                m[key] = new Rec { First = now };
                return kPending;
            }
            if (r.Hidden >= 0f) return kRepeat;
            if (now - r.First < kGapHours) return kPending;  // the same blocked moment: still one failure
            r.Hidden = now;
            return kLearned;
        }

        // true = leave this tile out of this Sim's list; household (or unknown) Sims always get EA's list
        public bool Hide(ulong lot, int key, float now, bool household)
        {
            if (household) return false;
            Dictionary<int, Rec> m;
            Rec r;
            if (!mLots.TryGetValue(lot, out m) || !m.TryGetValue(key, out r)) return false;
            if (Stale(r, now)) { m.Remove(key); return false; }
            return r.Hidden >= 0f;
        }

        // learned (hidden) tiles of lot, for the harness list
        public bool Learned(ulong lot, int key, float now) { return Hide(lot, key, now, false); }

        public void Forget(ulong lot) { if (lot == 0) mLots.Clear(); else mLots.Remove(lot); }

        static bool Stale(Rec r, float now)
        {
            if (now < r.First) return true;  // clock went back (load): start over
            return r.Hidden >= 0f ? now - r.Hidden >= kHideHours : now - r.First >= kPendHours;
        }
    }
}
