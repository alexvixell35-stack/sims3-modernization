namespace Ts3Fixes
{
    // Rules of firefalsefail (FireFalseFail.cs, docs/982). No game types: tools/selftest/firefalsefail runs these offline.
    public static class FireFalseFailCore
    {
        public const int kEa = 0;       // run EA's failure body (a real failure: counted, reaction, "can't reach" notice)
        public const int kStale = 1;    // the callback's state is no longer the situation's state: keep the lists right, change nothing
        public const int kAdvance = 2;  // the target needs no firefighter any more: go on to the next burning Sim or fire

        // yielding = EA's own test (its body does nothing outside a yielding context, so EA's body runs there).
        public static int Decide(bool on, bool yielding, bool current, bool targetGone)
        {
            if (!on || !yielding) return kEa;
            if (!current) return kStale;
            return targetGone ? kAdvance : kEa;
        }

        // A fire tile is gone when it was destroyed. A Sim is gone when deleted or no longer on fire.
        public static bool FireGone(bool hasFire, bool destroyed) { return !hasFire || destroyed; }
        public static bool SimGone(bool hasSim, bool destroyed, bool onFire) { return !hasSim || destroyed || !onFire; }

        // EA's list step for a stale Sim callback: back to the burning list only while that Sim still burns.
        public static bool BackToBurning(bool hasSim, bool destroyed, bool onFire) { return hasSim && !destroyed && onFire; }
    }
}
