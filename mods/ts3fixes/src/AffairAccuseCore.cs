namespace Ts3Fixes
{
    // Game-independent rule of affairaccuse (AffairAccuse.cs, docs/2084). Self-check: tools/selftest/affairaccuse.
    // One firing of EA's RomanceVisibilityState.CheckIfCoupleNeedsToAccuseEachOther for a couple A-B:
    //   aCheats / bCheats: EA's mSimAToSimB / mSimBToSimA == Cheating (A cheats on B / B cheats on A; EA never clears it)
    //   aOngoing / bOngoing: that Sim's affair still exists (EA's SocialTest.CommonCheatingTest, or the victim already
    //     feels betrayed and the cheater still has more than one active romance, EA's breakup path)
    //   autoAtoB / autoBtoA: EA's AutoPushAccuseOfCheating flags (A accuses B / B accuses A; EA never clears them)
    public static class AffairAccuseCore
    {
        public const int kEa = 0;          // EA's body unchanged
        public const int kMaskA = 1;       // hide A's stale Cheating mark from EA's body (restored after)
        public const int kMaskB = 2;       // hide B's
        public const int kMaskAutoAtoB = 4; // hide the stale "A accuses B" auto flag (B's affair is over)
        public const int kMaskAutoBtoA = 8; // hide the stale "B accuses A" auto flag
        public const int kPark = 16;       // no affair left: EA's body not run, the listener is removed (EA re-adds it on the next affair)

        // mutant: ["park ongoing","if (!liveA && !liveB) return kPark;",""]
        // mutant: ["mask live A","aCheats && !aOngoing","aCheats"]
        // mutant: ["auto flag kept","autoAtoB && !bOngoing","false"]
        public static int Decide(bool aCheats, bool bCheats, bool aOngoing, bool bOngoing, bool autoAtoB, bool autoBtoA)
        {
            if (!aCheats && !bCheats) return kEa;  // EA's body removes the listener itself
            bool liveA = aCheats && aOngoing, liveB = bCheats && bOngoing;
            if (!liveA && !liveB) return kPark;
            int m = kEa;
            if (aCheats && !aOngoing) m |= kMaskA;
            if (bCheats && !bOngoing) m |= kMaskB;
            if (autoAtoB && !bOngoing) m |= kMaskAutoAtoB;
            if (autoBtoA && !aOngoing) m |= kMaskAutoBtoA;
            return m;
        }

        // After EA's body: the auto flag EA used for its push, to clear (EA reads AtoB first). 0 = none.
        // pushed: EA's body went past its lot and distance checks (it stamps mWhenLastAccusedOfBetrayal there).
        // mutant: ["clear without push","if (!pushed) return 0;",""]
        // mutant: ["BtoA first","if (autoAtoB) return 4;","if (false) return 4;"]
        public static int UsedAutoFlag(bool pushed, bool autoAtoB, bool autoBtoA)
        {
            if (!pushed) return 0;
            if (autoAtoB) return 4;   // RomanceVisibilityFlags.AutoPushAccuseOfCheatingAtoB
            if (autoBtoA) return 8;   // ...BtoA (EA's values 2 and 4; mapped by the caller)
            return 0;
        }
    }
}
