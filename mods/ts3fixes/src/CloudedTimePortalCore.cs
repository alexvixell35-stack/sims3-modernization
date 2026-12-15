namespace Ts3Fixes
{
    // Pure decisions of CloudedTimePortal.cs (docs/370 §77; test audit docs/393 part B, gap 9): the page-in replay of a born
    // portal and the household's travel arrival wait (the arrival lot is the household's plan: paged in, never skipped; the wait
    // has a crash-guard ceiling, then EA's own not-there spawn). No game types: compiled offline by tools/selftest/farsimshells.
    public static class CloudedTimePortalCore
    {
        public const int kArriveFrames = 600;   // crash guard: ~10-20 s of frames, then EA's not-there spawn (logged)

        // replay at page-in: only with the lift on and only for a born row (a re-cloud row, kFlagPaged, is not replayed)
        public static bool Replay(bool lift, bool pagedRow) { return lift && !pagedRow; }
        // EA's PostWorldInit body ran with HasTravelData: the portal is not broken (initTravel: -1 not run, 0 / 1)
        public static bool Unbreak(int initTravel) { return initTravel == 1; }
        // a world change EA gave the loaded portals: one RestartPortal for the born one
        public static bool Restart(int worldChanges) { return worldChanges > 0; }

        // the travel arrival waits for the household's home lot only when it is still a born row
        public static bool ArriveWait(bool on, bool hasHome, int bornRows, int homeRow) { return on && hasHome && bornRows > 0 && homeRow >= 0; }
        // one more frame: the home is still out, under the ceiling, and its page-in has not failed
        public static bool ArriveMore(bool stillOut, int frames, bool failed) { return stillOut && frames < kArriveFrames && !failed; }
    }
}
