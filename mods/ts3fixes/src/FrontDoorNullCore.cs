namespace Ts3Fixes
{
    // frontdoornull decision (docs/698, FrontDoorNull.cs). Pure: no game types, compiled into the offline self-check
    // (tools/selftest/frontdoornull).
    public static class FrontDoorNullCore
    {
        public const int kLeave = 0;      // not EA's uncached "no door" exit: nothing to do
        public const int kCache = 1;      // remember the null (set FrontDoorCalculatedValidated, as EA does for a found door)
        public const int kWould = 2;      // switch off: EA recomputes on the next call (counted, the off arm's evidence)
        public const int kGate = 3;       // the lot has an electronic gate: its open state is read by the search and can change
                                          // outside build/buy, so EA's recompute is kept
        public const int kHousehold = 4;  // the player's household lot without frontdoornullhh

        // askedOverride: the call asked for kFrontDoorTypeOverride only (EA already caches its null).
        // resultNull: EA's GetFrontDoor returned null. calcValidated: the lot's FrontDoorCalculatedValidated after EA's call.
        // calcSet / overrideSet: the lot's calculated / override door guid is valid after EA's call.
        // EA's search ran and found nothing exactly when a calculated or default ask returns null with the flag still clear
        // and no door stored (any found door is stored by SetFrontDoor and sets the flag; EA's own early null exits leave
        // the flag set).
        public static int Decide(bool switchOn, bool hhOn, bool askedOverride, bool resultNull, bool calcValidated,
            bool calcSet, bool overrideSet, bool householdLot, bool hasGate)
        {
            if (askedOverride || !resultNull || calcValidated || calcSet || overrideSet) return kLeave;
            if (hasGate) return kGate;
            if (!switchOn) return kWould;
            if (householdLot && !hhOn) return kHousehold;
            return kCache;
        }

        // A call EA answers from its own flag without a search: calculated or default ask, flag set, no door stored.
        public static bool CachedNullAnswer(bool askedOverride, bool calcValidated, bool calcSet, bool overrideSet)
        {
            return !askedOverride && calcValidated && !calcSet && !overrideSet;
        }
    }
}
