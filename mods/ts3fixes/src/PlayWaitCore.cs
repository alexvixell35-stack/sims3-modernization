namespace Ts3Fixes
{
    // Game-independent part of playwaitguard and the "play: wait" lines (PlayWait.cs, docs/handoff/stuck-loading-1213.md): which
    // step of the Play flow is waiting, when a line is due, what counts as movement and when the guard may end EA's endless lot
    // wait. Free of game types so the offline self-test (tools/selftest/playwait) compiles it alone.
    // mutant: ["wait limit > instead of >=", "inLotWaitMs >= minMs", "inLotWaitMs > minMs"]
    // mutant: ["still limit > instead of >=", "stillMs >= stillMinMs", "stillMs > stillMinMs"]
    // mutant: ["our work in flight ignored", "!oursBusy && inLotWaitMs", "inLotWaitMs"]
    // mutant: ["step test dropped", "step == PlayWaitStep.LotWait && ", ""]
    // mutant: ["Moving ignores pending", "Changed(prev.Pending, now.Pending)", "false"]
    // mutant: ["Moving ignores the object count", "Changed(prev.LotObjects, now.LotObjects)", "false"]
    // mutant: ["first line at 5 s", "kFirstLogMs = 10000", "kFirstLogMs = 5000"]
    // mutant: ["movement does not reset the still time", "StillMs = 0;", ""]
    // mutant: ["a frozen process counts in full", "if (dt > PlayWaitCore.kStepMaxMs) dt = PlayWaitCore.kStepMaxMs;", ""]
    // mutant: ["test limits reach a normal game", "return test ? tuned : tuned > normal ? tuned : normal;", "return tuned;"]
    // mutant: ["an unreadable lot counts as still", "now.LotObjects < 0 || ", ""]
    // mutant: ["a lot that is not in is ignored", "if (!isOut) return PlayInStep.In;", "return PlayInStep.In;"]
    // mutant: ["a failed page-in is waited for", "if (failed) return PlayInStep.Failed;", ""]
    // mutant: ["the wait for the lot has no limit", "waitedMs >= limitMs ? PlayInStep.Limit : ", ""]
    // mutant: ["a standstill counts in full for the lot", "dt > kStepMaxMs ? kStepMaxMs : dt", "dt"]
    public enum PlayInStep { In, Wait, Failed, Limit }
    public enum PlayWaitStep { NotStarted, Masked, LotWait, AfterLot, Done }

    // a count of -1 = not readable
    public struct PlayWaitFacts
    {
        public bool MiniLoad, HouseholdActive, InLotWait, LotWaitDone, MapView;
        public int LotObjects, LotSims, Pending;   // Pending: objects the native wait still counts (native probe, sec. 5.4: not built, always -1)
        public int OursLeft;                       // clouded rows + queued page-ins + open page-in checks, any lot
        public bool OursBusy;                      // a page-in or drop of ours is in flight
    }

    public static class PlayWaitCore
    {
        public const int kFirstLogMs = 10000, kLogMax = 8, kMinMs = 120000, kStillMs = 60000, kStepMaxMs = 2000;

        // the chosen lot before EA's wait: in, worth another frame, failed, or over the limit
        public static PlayInStep InStep(bool isOut, bool failed, int waitedMs, int limitMs)
        {
            if (!isOut) return PlayInStep.In;
            if (failed) return PlayInStep.Failed;
            return waitedMs >= limitMs ? PlayInStep.Limit : PlayInStep.Wait;
        }
        public static int StepMs(int dt) { return dt < 0 ? 0 : dt > kStepMaxMs ? kStepMaxMs : dt; }

        public static PlayWaitStep Step(PlayWaitFacts f)
        {
            if (!f.MiniLoad) return PlayWaitStep.Done;
            if (f.LotWaitDone) return PlayWaitStep.AfterLot;
            if (f.InLotWait) return PlayWaitStep.LotWait;
            return f.HouseholdActive ? PlayWaitStep.Masked : PlayWaitStep.NotStarted;
        }

        // the step as text; without the WaitForLot hook an active family off the map can only be guessed at
        public static string StepText(PlayWaitFacts f, bool hooked)
        {
            PlayWaitStep s = Step(f);
            return s == PlayWaitStep.Masked && !hooked && !f.MapView ? "LotWait-or-sleep" : s.ToString();
        }

        // lines at 10, 30 and 60 s, then one a minute, kLogMax in all; lastLogMs = elapsed time at the last line (0 = none yet)
        public static bool LogDue(int elapsedMs, int lastLogMs)
        {
            if (lastLogMs >= (kLogMax - 2) * 60000) return false;
            int due = lastLogMs < kFirstLogMs ? kFirstLogMs : lastLogMs < 30000 ? 30000 : (lastLogMs / 60000 + 1) * 60000;
            return elapsedMs >= due;
        }

        static bool Changed(int a, int b) { return a >= 0 && b >= 0 && a != b; }   // unknown is not movement

        public static bool Moving(PlayWaitFacts prev, PlayWaitFacts now)
        {
            return now.OursBusy || Changed(prev.LotObjects, now.LotObjects) || Changed(prev.LotSims, now.LotSims)
                || Changed(prev.Pending, now.Pending) || Changed(prev.OursLeft, now.OursLeft);
        }

        public static bool EndDue(bool guardOn, PlayWaitStep step, int inLotWaitMs, int stillMs, int minMs, int stillMinMs, bool oursBusy)
        {
            return guardOn && step == PlayWaitStep.LotWait && !oursBusy && inLotWaitMs >= minMs && stillMs >= stillMinMs;
        }

        // the tuned limit; below the normal one only in the forced repro
        public static int Limit(int tuned, int normal, bool test) { return test ? tuned : tuned > normal ? tuned : normal; }
    }

    // one lot wait: feed it about once a second, true = the guard ends the wait now
    public sealed class PlayWaitClock
    {
        public int WaitMs, StillMs;
        int mLast;
        PlayWaitFacts mPrev;

        public PlayWaitClock(int nowMs, PlayWaitFacts f) { mLast = nowMs; mPrev = f; }

        public bool Feed(int nowMs, PlayWaitFacts now, bool guardOn, int minMs, int stillMinMs)
        {
            int dt = unchecked(nowMs - mLast);
            mLast = nowMs;
            if (dt < 0) dt = 0;
            // a frozen game or a sleeping laptop is not time the lot had to load in
            if (dt > PlayWaitCore.kStepMaxMs) dt = PlayWaitCore.kStepMaxMs;
            WaitMs += dt;
            StillMs += dt;
            if (now.LotObjects < 0 || PlayWaitCore.Moving(mPrev, now)) StillMs = 0;   // a lot that cannot be read never proves stillness
            // keep the last known counts: 5, unreadable, 7 is movement
            PlayWaitFacts keep = now;
            if (keep.LotObjects < 0) keep.LotObjects = mPrev.LotObjects;
            if (keep.LotSims < 0) keep.LotSims = mPrev.LotSims;
            if (keep.Pending < 0) keep.Pending = mPrev.Pending;
            if (keep.OursLeft < 0) keep.OursLeft = mPrev.OursLeft;
            mPrev = keep;
            return PlayWaitCore.EndDue(guardOn, PlayWaitCore.Step(now), WaitMs, StillMs, minMs, stillMinMs, now.OursBusy);
        }
    }
}
