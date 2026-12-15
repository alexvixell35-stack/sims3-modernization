namespace Ts3Fixes
{
    // docs/405 §9 / §10, pure (tools/selftest/cloudinggates area VEN).
    // §9: a page-in can nest inside our own destroy loop (EA's managed Destroy of a visitor / paper boy / map-tagged object runs
    // GoHome, situation exits, tag removal synchronously); the native destroy's only managed entry is event 0x13, already gated
    // (docs/405 §7). The loop raises the same depth the native dispatchers raise, so CbPageIn defers to the next CbStep.
    // §10: the B4 EP-venue targets kept loaded on a new game (SV Central Park) go to the re-cloud job once EA's placement returned.
    // mutant: ["destroy gate switch ignored","return destroyGateOn ? d.Enter(kDestroySrc) : null;","return d.Enter(kDestroySrc);"]
    // mutant: ["destroy depth never left","if (token != null) d.Leave(token);",""]
    // mutant: ["any source is our destroy","return src == kDestroySrc;","return src != null;"]
    // mutant: ["queued before EA returned","placingLoad && returned && kept > 0","placingLoad && kept > 0"]
    // mutant: ["queued on any load","switchOn && placingLoad && returned","switchOn && returned"]
    // mutant: ["handed during a save","jobFree && !saving && nowUs","jobFree && nowUs"]
    // mutant: ["retry gap ignored","!saving && nowUs >= dueUs","!saving"]
    // mutant: ["lost answer handed for ever","return lostOnce ? 1 : 2;","return 2;"]
    // mutant: ["our running op not waited for","if (busy && ours) return 3;",""]
    public static class CloudedReentryCore
    {
        public const string kDestroySrc = "ourdestroy";
        // null = nothing raised (switch off); else the outer source Leave restores
        public static string DestroyEnter(bool destroyGateOn, CloudedVenuesCore.NativeEvDepth d) { return destroyGateOn ? d.Enter(kDestroySrc) : null; }
        public static void DestroyLeave(string token, CloudedVenuesCore.NativeEvDepth d) { if (token != null) d.Leave(token); }
        // a defer asked while our destroy loop is the innermost source (counter 6271)
        public static bool OurDestroy(string src) { return src == kDestroySrc; }

        // §10: queue the kept targets once, only after EA's placement returned on a placing (new game) load, switch on
        public static bool EpQueue(bool switchOn, bool placingLoad, bool returned, int kept) { return switchOn && placingLoad && returned && kept > 0; }
        // hand the next queued lot to the re-cloud job: live mode, job free, no save, its retry gap over
        public static bool EpHand(bool live, bool jobFree, bool saving, long dueUs, long nowUs) { return live && jobFree && !saving && nowUs >= dueUs; }
        // after the hand (sRcJob is shared with the save-complete / second-pass feeds, lane B's trigger and harness ops):
        // 3 wait (our op still runs), 0 out, 1 stays in, 2 hand again. Another job holding sRcJob means ours ended and its answer
        // was lost: the lot's state decides, else one more hand (never dropped unseen, never a loop). answerAfter = SaveAllCore.After.
        public static int EpAfter(bool busy, bool ours, bool lotOut, bool lostOnce, int answerAfter)
        {
            if (busy && ours) return 3;
            if (lotOut) return 0;
            if (busy) return lostOnce ? 1 : 2;
            return answerAfter;
        }
    }
}
