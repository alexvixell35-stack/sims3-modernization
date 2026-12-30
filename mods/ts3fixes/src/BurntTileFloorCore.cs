using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent memo of BurntTileFloor.cs (burnttilefloor, docs/277 §8.4), checked offline by tools/selftest/burnttilefloor.
    //
    // A tile is hidden only after two NoDestination failures at least kGapHours apart (one failure can be a temporary
    // blocker: a Sim standing there, an object briefly in the way), for kHideHours, from every Sim. A first failure with no second one within kPendHours is forgotten. Times are sim-hours.
    // Renewal (PR #850, v0.3.7): a hidden tile's record outlives kHideHours; when one such expired tile fails again, every
    // expired tile of its lot is hidden again at once (one failed try per lot and expiry, not two per tile).
    // mutant: ["one failure hides", "if (now - r.First < kGapHours) return kPending;", ""]
    // mutant: ["gap boundary", "now - r.First < kGapHours", "now - r.First <= kGapHours"]
    // mutant: ["no lot cap", "if (m.Count >= kMaxPerLot) return kFull;", ""]
    // mutant: ["pending hides", "return r.Hidden >= 0f && now - r.Hidden < kHideHours;", "return true;"]
    // mutant: ["hidden for ever", "now - r.Hidden < kHideHours", "true"]
    // mutant: ["no renewal", "o.Hidden = now; Renewed++;", ""]
    // mutant: ["renewal takes live tiles", "now - o.Hidden >= kHideHours", "true"]
    // mutant: ["pending kept for ever", "now - r.First >= kPendHours", "false"]
    // mutant: ["clock going back ignored", "if (now < r.First) return true;", ""]
    // mutant: ["forget all forgets nothing", "if (lot == 0) mLots.Clear(); else", ""]
    // mutant: ["stale record teaches", "&& Stale(r, now)) { m.Remove(key); r = null; }", "&& false) { m.Remove(key); r = null; }"]
    public sealed class BtMemo
    {
        public const float kGapHours = 1f, kPendHours = 24f, kHideHours = 6f;
        public const int kPending = 0, kLearned = 1, kRepeat = 2, kFull = 4, kRenewed = 5;
        public const int kMaxPerLot = 256;

        sealed class Rec { public float First, Hidden = -1f; }
        readonly Dictionary<ulong, Dictionary<int, Rec>> mLots = new Dictionary<ulong, Dictionary<int, Rec>>();

        public int Renewed;  // tiles hidden again by the last kRenewed
        public int Count { get { return mLots.Count; } }
        public bool HasLot(ulong lot) { return mLots.ContainsKey(lot); }

        // a NoDestination failure on tile key of lot
        public int Fail(ulong lot, int key, float now)
        {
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
            if (r.Hidden >= 0f)
            {
                if (now - r.Hidden < kHideHours) return kRepeat;
                Renewed = 0;
                foreach (Rec o in m.Values) if (o.Hidden >= 0f && now - o.Hidden >= kHideHours) { o.Hidden = now; Renewed++; }
                return kRenewed;
            }
            if (now - r.First < kGapHours) return kPending;  // the same blocked moment: still one failure
            r.Hidden = now;
            return kLearned;
        }

        // true = leave this tile out: a learned (hidden) tile
        public bool Hide(ulong lot, int key, float now)
        {
            Dictionary<int, Rec> m;
            Rec r;
            if (!mLots.TryGetValue(lot, out m) || !m.TryGetValue(key, out r)) return false;
            if (Stale(r, now)) { m.Remove(key); return false; }
            return r.Hidden >= 0f && now - r.Hidden < kHideHours;
        }

        public void Forget(ulong lot) { if (lot == 0) mLots.Clear(); else mLots.Remove(lot); }

        static bool Stale(Rec r, float now)
        {
            if (now < r.First) return true;  // clock went back (load): start over
            return r.Hidden < 0f && now - r.First >= kPendHours;  // hidden records stay, for the renewal
        }
    }
}
