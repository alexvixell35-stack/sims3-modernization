namespace Ts3Fixes
{
    // hbdockretry harness check (docs/2652). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // HbDockRetryCheck run: the retry rows (only a failed step with waitForPush, a driver Sim, the switch on, no exit
        //   reason, fewer than kHdrTries retries run) and the counters.
        //   result  one line "hbdockretry result (switch on|off): would 28722=, docked 28720=, left 28721=, gave up 28724=,
        //           exit 28725=, no driver 28726=, retries 28727=, errors 28723=" (also to ts3native.log for the queue's logRequire)
        public static object HbDockRetryCheck(string what)
        {
            int[] c = PatchCounters();
            string sw = ShortcutOn("hbdockretry") ? "on" : "off";
            string counters = "would 28722=" + c[kHdrWould] + ", docked 28720=" + c[kHdrReturn] + ", left 28721=" + c[kHdrLeave]
                + ", gave up 28724=" + c[kHdrGaveUp] + ", exit 28725=" + c[kHdrExit] + ", no driver 28726=" + c[kHdrNoDriver]
                + ", retries 28727=" + c[kHdrRetries] + ", errors 28723=" + c[kHdrErrors];
            if (what == "result")
            {
                string line = "hbdockretry result (switch " + sw + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "hbdockretry <run|result>";
            bool rows = HdrRetry(false, true, true, true, false, 0) && HdrRetry(false, true, true, true, false, kHdrTries - 1)
                && !HdrRetry(false, true, true, true, false, kHdrTries) && !HdrRetry(true, true, true, true, false, 0)
                && !HdrRetry(false, false, true, true, false, 0) && !HdrRetry(false, true, false, true, false, 0)
                && !HdrRetry(false, true, true, false, false, 0) && !HdrRetry(false, true, true, true, true, 0)
                && HdrAutoEnds(false, false) && HdrAutoEnds(true, true) && !HdrAutoEnds(true, false);
            return "hbdockretry check (switch " + sw + ", tries " + kHdrTries + ", wait " + kHdrWaitMinutes + " sim-min): rows=" + rows
                + "; verdict: " + (!rows ? "UNEXPECTED" : sw == "on" ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}
