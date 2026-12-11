namespace Ts3Fixes
{
    // intolotcache / intolotcachehh decisions (docs/892, IntoLotCache.cs). Pure: no game types, compiled into the offline
    // self-check (tools/selftest/intolotcache).
    public static class IntoLotCacheCore
    {
        // Ours, not EA's: an entry this fix saw erased by one Sim's failed plan is decided again at most once per lot per this
        // many sim-minutes, so a stranded Sim that keeps calling GoHome costs one extra plan an hour, not one per call.
        public const float kRetryMinutes = 60f;

        public const int kAct = 1, kWould = 2, kHousehold = 3;

        // Base switch for every lot; the player's household lot also needs the hh switch (hh alone does nothing).
        public static int Scope(bool on, bool hh, bool hhLot)
        {
            if (!on) return kWould;
            if (hhLot && !hh) return kHousehold;
            return kAct;
        }

        // Lot.SetFrontDoor: the stored front door (calculated or override) changed while the entry cache is validated, so the
        // cached point (the old door's inside routing slot) is stale. A SetFrontDoor that runs inside the lot's own
        // PlanRouteIntoLot (its FindFrontDoor) picks the door that very call is about to use: left alone.
        public static bool FrontDoorStale(bool validated, bool inOwnPlan, ulong calcBefore, ulong calcAfter, ulong ovBefore, ulong ovAfter)
        {
            return validated && !inOwnPlan && (calcBefore != calcAfter || ovBefore != ovAfter);
        }

        // After a Lot.PlanRouteIntoLot call: this call validated the cache and left no spot (EA sets the flag first and resets
        // the spot when this Sim's plan to it fails). Non-humans are lotentrypet's (docs/500); the entry is kept the same.
        public static bool Erased(bool validatedAtEntry, bool validatedNow, bool human, bool spotInvalid)
        {
            return !validatedAtEntry && validatedNow && human && spotInvalid;
        }

        // Before a call: an entry this fix saw erased, still validated with no spot, is decided again once the wait passed
        // (or the sim clock went back, e.g. a load).
        public static bool Retry(bool recorded, bool validated, bool spotInvalid, float now, float erasedAt)
        {
            return recorded && validated && spotInvalid && (now < erasedAt || now - erasedAt >= kRetryMinutes);
        }
    }
}
