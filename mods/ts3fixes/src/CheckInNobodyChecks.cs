namespace Ts3Fixes
{
    // checkinnobody harness check (docs/2808). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // CheckInNobodyCheck run: the rule rows (only a failed Run on the desk's lot that waited the full timeout, was not cancelled
        //   and still has nobody attending counts as the clerk wait running out).
        //   result  one line "checkinnobody result (switch on|off): would 30180=, fixed 30181=, errors 30182=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object CheckInNobodyCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("checkinnobody");
            string counters = "would 30180=" + c[kCinWould] + ", fixed 30181=" + c[kCinFixed] + ", errors 30182=" + c[kCinErrors];
            if (what == "result")
            {
                string line = "checkinnobody result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "checkinnobody <run|result>";
            bool rows = CinTimedOut(false, true, 50f, 50f, false, false)
                && !CinTimedOut(true, true, 50f, 50f, false, false)     // the check-in went ahead
                && !CinTimedOut(false, false, 60f, 50f, false, false)   // route to the lot failed
                && !CinTimedOut(false, true, 49f, 50f, false, false)    // ended before the timeout
                && !CinTimedOut(false, true, 60f, 50f, true, false)     // cancelled (exit reason set)
                && !CinTimedOut(false, true, 60f, 50f, false, true);    // a clerk is at the desk
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "checkinnobody check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", timeout " + CinTimeoutMin() + " sim-min; verdict: " + verdict + "; " + counters;
        }
    }
}
