namespace Ts3Fixes
{
    // Harness checks of ProclaimFix.cs (docs/12315). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ProclaimwaitCheck(string what) { return SpkgCheck("proclaimwait", what, kSpkgWait); }
        public static object ProclaimawayCheck(string what) { return SpkgCheck("proclaimaway", what, kSpkgAway); }
        public static object LecturelistenCheck(string what) { return SpkgCheck("lecturelisten", what, kSpkgListen); }

        static object SpkgCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2] + (would == kSpkgWait ? ", no answer " + kSpkgNoAnswer + "=" + c[kSpkgNoAnswer] : "");
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            // EA's names behind the hooks, and the pure rows
            bool names = sSpkgLinked != null && sSpkgLoved != null
                && sSpkgAnswer != null && sSpkgLimit != null && sSpkgCheer != null && sSpkgWatchLecture != null;
            bool rows = SpkgWaits(true, false, false, 0f, 30f) && !SpkgWaits(false, false, false, 0f, 30f) && !SpkgWaits(true, true, false, 0f, 30f) && !SpkgWaits(true, false, true, 0f, 30f)
                && !SpkgWaits(true, false, false, 30f, 30f) && SpkgRejected(0) && SpkgRejected(1) && !SpkgRejected(2) && !SpkgRejected(3);
            return sw + " check (switch " + (on ? "on" : "off") + "): names=" + names + ", rows=" + rows + "; verdict: " + (!names || !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
