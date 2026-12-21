namespace Ts3Fixes
{
    // Game-independent rule of djboohome (DjBooHome.cs, docs/2582). Self-check: tools/selftest/djboohome.
    public static class DjBooHomeCore
    {
        // Did EA's DJTurntable.BooDJ.Run take its "booing Sim leaves" branch? The Sim had a boo time before Run, EA's
        // HasBooTimeExpired said no (it removes the entry itself only when it says yes), and the entry is gone after Run
        // (only the leave branch removes it then).
        // mutant: ["expired wait counted as leave","return hadEntry && expiredKnown && !expired && !hasEntryAfter;","return hadEntry && !hasEntryAfter;"]
        public static bool LeaveFired(bool hadEntry, bool expiredKnown, bool expired, bool hasEntryAfter)
        {
            return hadEntry && expiredKnown && !expired && !hasEntryAfter;
        }

        public const int kEa = 0;          // EA's result stays
        public const int kVirtualHome = 1; // NPC with no home lot: EA's GoToLot(null) failed its Test, so EA's Sim.MakeSimGoHome
        public const int kCancellable = 2; // player's Sim with a home lot: EA's go-home stays, the player may cancel it
        // mutant: ["player's Sim sent home","if (homeLotNull) return leaveFired && !selectable ? kVirtualHome : kEa;","if (homeLotNull) return leaveFired ? kVirtualHome : kEa;"]
        public static int Decide(bool on, bool leaveFired, bool homeLotNull, bool selectable, bool pushedFound, bool cancellable)
        {
            if (!on) return kEa;
            if (homeLotNull) return leaveFired && !selectable ? kVirtualHome : kEa;
            return selectable && pushedFound && !cancellable ? kCancellable : kEa;
        }
    }
}
