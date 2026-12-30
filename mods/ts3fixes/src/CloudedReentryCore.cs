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
    // mutant: ["our running op not waited for","if (ours) return 3;",""]
    // mutant: ["second pass never steps back","return venueQueued && nowUs >= dueUs &&","return false &&"]
    // mutant: ["save cut re-hand unbounded","&& cuts < kSaveCutMax; }","; }"]
    // mutant: ["any refusal handed again","ans != null && ans.EndsWith(\"frozen lot cancelled (save)\") &&","ans != null &&"]
    // mutant: ["second pass waits in the retry gap","venueQueued && nowUs >= dueUs &&","venueQueued &&"]
    // mutant: ["second pass starves","(sinceUs == 0 || nowUs - sinceUs < kYieldMaxUs)","true"]
    // mutant: ["given back without a maximum","return behind < left ? behind : left;","return behind;"]
    // mutant: ["old answer read after a new begin","{ m.Remove(op); }","{ }"]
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
        // §10: a new game on a world with a born list on disk runs no mark, so the venues EA places now are collected at placement:
        // every target that is not born (a born one stays as before). null = nothing to add (marked load, save load, wizard, switch off).
        public static System.Collections.Generic.List<ulong> EpUnmarked(bool switchOn, bool marked, bool newGame, bool placement,
            System.Collections.Generic.List<ulong> targets, System.Predicate<ulong> born)
        {
            if (!switchOn || marked || !newGame || !placement || targets == null) return null;
            return targets.FindAll(id => !born(id));
        }
        // hand the next queued lot to the re-cloud job: live mode, job free, no save, its retry gap over
        // native OutBegin -7 is one code for three causes: a page-in in flight (any lot), this lot already clouded, the set full.
        // Only the first is not final. "(retry)": the owner queues the lot again (SaveAllCore.After), the job slot is not held.
        // Never " in flight": RcStep would hold the slot, and a lot with a job counts as unloading (teleport/arrive gates).
        public const int kPageInMaxMs = 600000;   // hard maximum: many born lots load one by one
        public const string kPageInBusy = " (page-in busy) (retry)";
        public static string BeginRetry(int rc, ulong flight, bool inSet, bool full) { return rc == -7 && flight != 0 && !inSet && !full ? kPageInBusy : ""; }
        // ep-venue: page-ins outlast the 60 s retry window, so this answer has its own maximum, counted from the lot's first try
        public static bool EpPageInAgain(string ans, long t0Us, long nowUs) { return ans != null && ans.EndsWith(kPageInBusy) && nowUs - t0Us < kPageInMaxMs * 1000L; }
        // no new try (walk, checks) while the page-in still flies, OutBegin would refuse again; at the maximum one last try
        public static bool EpPageInHold(long t0Us, ulong flight, long nowUs) { return t0Us != 0 && flight != 0 && nowUs - t0Us < kPageInMaxMs * 1000L; }
        public static bool EpHand(bool live, bool jobFree, bool saving, long dueUs, long nowUs) { return live && jobFree && !saving && nowUs >= dueUs; }
        // after the hand (sRcJob is shared with the save-complete / second-pass feeds, lane B's trigger and harness ops):
        // 3 wait (our op still runs), 0 out, 1 stays in, 2 hand again. Our answer is kept per op (JobAnswers); a job that ended
        // with none (world quit): the lot's state decides, else one more hand (never dropped unseen, never a loop). answerAfter = SaveAllCore.After.
        public static int EpAfter(bool ours, bool lotOut, bool answered, bool lostOnce, int answerAfter)
        {
            if (ours) return 3;
            if (lotOut) return 0;
            if (!answered) return lostOnce ? 1 : 2;
            return answerAfter;
        }
        // savematrix-slot4-1220: the save cancels a frozen re-cloud ("decision 3: cancel, restart after the save"); that answer is
        // not final for an ep-venue lot: hand it again after the save, at most kSaveCutMax times per lot (counter 9586)
        public const int kSaveCutMax = 3;
        public static bool EpSaveCut(string ans, int cuts) { return ans != null && ans.EndsWith("frozen lot cancelled (save)") && cuts < kSaveCutMax; }

        // savematrix-slot4-1221 race test (harness only, off): the owner's job ended with the slot free (a step-tail flush ends it
        // after the feed step ran); the owner holds its read until another job has the slot, at most kRaceHoldUs (seenUs = first free step, 0 = none)
        public const long kRaceHoldUs = 10000000L;
        public static bool EpRaceHold(bool on, bool slotFree, long seenUs, long nowUs)
        {
            return on && slotFree && (seenUs == 0 || nowUs - seenUs < kRaceHoldUs);
        }
        // savematrix rerun12: one log line per owner read under the race test: who held the slot then, and whether the owner's own
        // answer was still kept. The hold line above is missing when the competitor already has the slot; this one is always there
        public static string EpRaceRead(ulong lot, string slot, string ans)
        {
            return "cloudedborn: ep-venue race-test read lot=0x" + lot.ToString("X16") + " slot=" + (slot ?? "none") + " own-answer=" + (ans != null ? "yes" : "no");
        }

        // a due ep-venue lot goes before the next second-pass lot; during its retry gap the second pass runs, and it never
        // steps back longer than kYieldMaxUs (sinceUs = its first step back for this lot, 0 = none yet)
        public const long kYieldMaxUs = 60000000L;
        public static bool SecondYields(bool venueQueued, long dueUs, long sinceUs, long nowUs)
        {
            return venueQueued && nowUs >= dueUs && (sinceUs == 0 || nowUs - sinceUs < kYieldMaxUs);
        }

        // time a due lot waited behind another job is given back to its retry limit, kYieldMaxUs in all per lot
        public static long GiveBack(long dueUs, long givenUs, long nowUs)
        {
            if (dueUs <= 0 || nowUs <= dueUs) return 0;
            long left = kYieldMaxUs - givenUs, behind = nowUs - dueUs;
            return behind < left ? behind : left;
        }
    }

    // the last answer of each re-cloud op, for the queue that handed it: the job slot is shared, so the next job may begin before
    // the owner looks. One entry per op string (one per lot); the same op's next begin drops it, a world change drops all.
    public sealed class JobAnswers
    {
        readonly System.Collections.Generic.Dictionary<string, string> m = new System.Collections.Generic.Dictionary<string, string>();
        public void Begin(string op) { m.Remove(op); }
        public void End(string op, string answer) { if (op != null && answer != null) m[op] = answer; }
        public string Of(string op) { string a; return op != null && m.TryGetValue(op, out a) ? a : null; }
        public void Clear() { m.Clear(); }
    }
}
