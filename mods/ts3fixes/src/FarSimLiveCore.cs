using System.Collections.Generic;

namespace Ts3Fixes
{
    // FS-9 of docs/340 §6.3: the parts of the observation queue and of the live relationship drift that need no game types
    // (offline self-test tools/selftest/farsimlive). FarSimLive.cs is the game side.
    public static class FarSimLiveCore
    {
        // Observation requests (docs/345 §4.2 rules 3 and 6): a hook only adds an id. The far task drains them once per
        // running frame, in id order, so the trace does not depend on hook order; while paused nothing drains (docs/345 §11:
        // no go-live while paused, the request waits for the first running tick). Duplicates collapse; a full list drops the
        // request and counts it (the boundary pass still sees the Sim).
        public sealed class Seen
        {
            readonly List<ulong> mIds = new List<ulong>();
            public readonly int Cap;
            public int Dropped;
            public Seen(int cap) { Cap = cap; }
            public int Count { get { return mIds.Count; } }
            public bool Add(ulong id)
            {
                if (mIds.Contains(id)) return false;
                if (mIds.Count >= Cap) { Dropped++; return false; }
                mIds.Add(id);
                return true;
            }
            public List<ulong> Take() { List<ulong> l = new List<ulong>(mIds); mIds.Clear(); l.Sort(); return l; }
            public void Clear() { mIds.Clear(); }
        }

        // Drift days of one pair (docs/345 §6.4): the midnights both sides spent far, at most max (the last ones). The pair
        // is applied once, at the first of the two restores, and then leaves the other side's snapshot. A later far stretch
        // of either side starts at or after that restore, so its first counted midnight (day(start) + 1) lies after every
        // midnight already counted: no midnight counts twice. Returns the day count; day0 = the first day.
        public static int DriftDays(long farA, long farB, long now, long ticksPerDay, int max, out int day0)
        {
            long from = farA > farB ? farA : farB;
            day0 = (int)(from / ticksPerDay) + 1;
            int day1 = (int)(now / ticksPerDay);
            if (day1 - day0 + 1 > max) day0 = day1 - max + 1;
            return day1 >= day0 ? day1 - day0 + 1 : 0;
        }

        public delegate int SharedFn(int day);

        // Model drift of one pair over the days: FarSimModel.RelDriftDay per day, the per-stretch cap. ep: the episode of
        // the lower id (the side that owns the draw), so the answer does not depend on which side restores first.
        public static int PairDrift(ulong worldSeed, ulong a, ulong b, uint ep, int day0, int days, int ltrAtFar, int cap, SharedFn shared)
        {
            int model = 0;
            for (int day = day0; day < day0 + days; day++)
                model += FarSimModel.CapStretch(model, FarSimModel.RelDriftDay(worldSeed, a, b, ep, (uint)day, shared(day), ltrAtFar), cap);
            return model;
        }

        // FS-18 career drift of one placeholder stretch (docs/345 §6.4): FarSimModel.CareerDriftDay per midnight spent as a
        // placeholder, the last max days. One write at the restore; a later stretch starts after it, so no day counts twice.
        public static int CareerDrift(ulong worldSeed, ulong id, uint ep, long since, long now, long ticksPerDay, int max, out int days)
        {
            int day0, sum = 0;
            days = DriftDays(since, since, now, ticksPerDay, max, out day0);
            for (int day = day0; day < day0 + days; day++) sum += FarSimModel.CareerDriftDay(worldSeed, id, ep, (uint)day);
            return sum;
        }

        public delegate bool SameFn(int delta);

        // The part of delta that keeps the pair in its current state (docs/347 §1.2: then ChangeState returns at its first
        // check: no event, notice or partner change). same(d) = EA's CalculateLTRState at liking + d is the current state.
        public static int KeepState(int delta, SameFn same)
        {
            int sg = delta > 0 ? 1 : -1;
            while (delta != 0 && !same(delta)) delta -= sg;
            return delta;
        }
    }
}
