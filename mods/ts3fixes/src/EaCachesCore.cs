using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-free rules of docs/746 (EaCaches.cs), compiled alone by tools/selftest/eacaches.
    public static class EaCachesCore
    {
        // ---- agingscan: Household.IsSomeActiveSimAging ----
        public const int kAgeEa = 0, kAgeFalse = 1, kAgeVerify = 2;

        // What answers this call. locksEmpty = Gameflow holds no save lock (no running interaction disabled saving);
        // verified = EA's scan already ran once in this world with no save lock and found no cake flagged;
        // stale = that scan found a cake flagged while no save lock was held (shortcut off for this world).
        public static int AgingDecide(bool on, bool locksEmpty, bool verified, bool stale)
        {
            if (!on || stale || !locksEmpty) return kAgeEa;
            return verified ? kAgeFalse : kAgeVerify;
        }

        // ---- startdup: duplicate persisted alarms / reaction broadcasters re-added at OnStartup after a load ----
        // before / after: the owner's keys (one per alarm or broadcaster: callback identity) before and after EA's startup;
        // the same key may appear more than once. Returns the indices into `after` that are duplicates of a key that was
        // there before (each before-entry pairs with at most one added entry).
        public static List<int> AddedDuplicates(IList<string> before, IList<string> after, IList<bool> addedNow)
        {
            Dictionary<string, int> left = new Dictionary<string, int>();
            for (int i = 0; i < before.Count; i++)
            {
                int n;
                left.TryGetValue(before[i], out n);
                left[before[i]] = n + 1;
            }
            List<int> r = new List<int>();
            for (int i = 0; i < after.Count; i++)
            {
                if (!addedNow[i]) continue;
                int n;
                if (!left.TryGetValue(after[i], out n) || n == 0) continue;
                left[after[i]] = n - 1;
                r.Add(i);
            }
            return r;
        }

        // ---- activeactornull: what a guarded site does when the active / selected Sim is null ----
        // ShouldDoDeathEvent with no selected Sim: EA's first two terms; the third (dead Sim on the selected Sim's home lot)
        // cannot hold with no selected Sim.
        public static bool DeathEventNoSelected(bool deadSim, bool householdActive, bool onActiveLot)
        {
            return deadSim && (householdActive || onActiveLot);
        }

        // FishTank.OnShouldFeedAutonomously with no active Sim: EA's first branch (feed all fish) when the tank's lot is not
        // the active lot (a null home is never the tank's lot); otherwise EA's body (its first term is false, no read).
        public static bool FeedNoActive(bool lotActive) { return !lotActive; }
    }
}
