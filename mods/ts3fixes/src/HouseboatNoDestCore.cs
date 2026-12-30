using System;

namespace Ts3Fixes
{
    // houseboatnodest (docs/2006, HouseboatNoDest.cs): pure rules of the log-only dump, kept apart for the offline self-check
    // (tools/selftest/houseboatnodest). A Sim is due for one dump when its plans from one spot end with no destination
    // (RoutePlanResultType 10) kMinPlans times in a row, for at least kMinTargets different goals, and its last dump is
    // older than kCooldownMinutes (sim minutes). Any other plan result, or a move off the spot, starts the count again.
    public static class HouseboatNoDestCore
    {
        public const float kSpotTol = 1.0f;     // m, flat
        public const float kMaxDy = 0.5f;       // m, height
        public const int kMinPlans = 3;
        public const int kMinTargets = 2;
        public const int kMaxTargets = 4;       // ids kept per Sim (only "two or more" is read)
        public const float kCooldownMinutes = 360f;
        public const int kMaxRecs = 64;         // Sims tracked; the table is cleared past it

        // Counter slots (reservation fixes-119204, docs/registry.md).
        public const int kSlot = 119204;
        public const int kCNoDest = 0;      // no-destination plans looked at (switch on)
        public const int kCDump = 1;        // dumps written
        public const int kCDumpBoat = 2;    // of them, Sims whose current lot is a houseboat lot
        public const int kCLotStale = 3;    // dumps where the lot at the Sim's point is not its LotCurrent
        public const int kCStartBad = 4;    // dumps where the plan's start point is not routable for that route
        public const int kCGoalBad = 5;     // dumps where the goal point is not routable for that route
        public const int kCCapped = 6;      // dumps due but dropped by the line cap
        public const int kCErrors = 7;      // errors (caught)
        public const int kSlots = 8;

        public static bool SameSpot(float flat, float dy)
        {
            return flat <= kSpotTol && Math.Abs(dy) <= kMaxDy;
        }

        // ids: the goal ids seen so far in this streak (0 = unused); returns the new count of distinct ids.
        public static int AddTarget(ulong[] ids, ulong id)
        {
            int n = 0;
            bool have = false;
            for (int i = 0; i < ids.Length; i++)
            {
                if (ids[i] == 0) continue;
                n++;
                if (ids[i] == id) have = true;
            }
            if (have || id == 0) return n;
            for (int i = 0; i < ids.Length; i++)
            {
                if (ids[i] != 0) continue;
                ids[i] = id;
                return n + 1;
            }
            return n;  // full: kMaxTargets already counted
        }

        public static bool Due(int plans, int targets, bool cooling)
        {
            return !cooling && plans >= kMinPlans && targets >= kMinTargets;
        }

        public static bool Cooling(long now, long last, long cooldownTicks)
        {
            return last != 0 && now - last >= 0 && now - last < cooldownTicks;
        }
    }
}
