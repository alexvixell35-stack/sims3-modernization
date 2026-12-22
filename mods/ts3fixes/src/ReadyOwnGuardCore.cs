namespace Ts3Fixes
{
    // readyownguard (docs/2237, default on): AsyncWait's READY gate on a ts3native without JOBBUSY op 3. readyowndone
    // (docs/664) asks op 3 on the plan's own route and skips the READY poll while it answers "busy". A ts3native built
    // before op 3 (JyBusy takes op 0-2 only) passes the ask on to EA's GetOption, and that answer kept every async wait
    // skipping READY until the 1000-poll cap (~33 s a plan; 12-19 runs). On a ts3native with op 3, "busy" needs a running
    // job, so op 0 on the probe route says busy too; "op 3 busy, op 0 idle" can only come from the fall-through (or from a
    // job that ended between the two asks). Pure rules here; RouteBackoff.cs ReadyOwnBusy asks and counts.
    public static class ReadyOwnGuardCore
    {
        // contradictions before the session gives up on op 3 (a job that ends between the two asks gives at most one per wait)
        public const int kMissMax = 3;

        // mutant: ["op0 ignored","op3Busy && !op0Busy","op3Busy"]
        // mutant: ["op3 ignored","op3Busy && !op0Busy","!op0Busy"]
        // mutant: ["or for and","op3Busy && !op0Busy","op3Busy || !op0Busy"]
        public static bool Contradicts(bool op3Busy, bool op0Busy) { return op3Busy && !op0Busy; }

        // mutant: ["off by one","misses >= kMissMax","misses > kMissMax"]
        // mutant: ["never","misses >= kMissMax","false"]
        public static bool GiveUp(int misses) { return misses >= kMissMax; }

        // The count after one answer pair. Op 3 "idle" comes only from a ts3native that has op 3 (it is how every wait there ends;
        // one without it answered busy each time, 12-20 runs). After it the count stands at kKnown for the session: short jobs back to
        // back can end between the two asks several times in a row, and that must not cost a good native its op 3.
        // mutant: ["no known","!op3Busy || misses == kKnown ? kKnown :","!op3Busy ? 0 :"]
        // mutant: ["counts agreements","Contradicts(op3Busy, op0Busy) ? misses + 1","op3Busy ? misses + 1"]
        public const int kKnown = -1;
        public static int Misses(int misses, bool op3Busy, bool op0Busy) { return !op3Busy || misses == kKnown ? kKnown : Contradicts(op3Busy, op0Busy) ? misses + 1 : misses; }
    }
}
