namespace Ts3Fixes
{
    // Harness checks of HouseboatPilot.cs (docs/11102). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object AutopilotportCheck(string what) { return HbpCheck("autopilotport", what, kHbpPort); }
        public static object AutopilothomeCheck(string what) { return HbpCheck("autopilothome", what, kHbpHome); }
        public static object AutopilotreachCheck(string what) { return HbpCheck("autopilotreach", what, kHbpReach); }
        public static object HbleavenoticeCheck(string what) { return HbpCheck("hbleavenotice", what, kHbpNotice); }

        // would / fixed / errors are three slots in a row
        static object HbpCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = HbpMaySend(true, false, false, true, true, true, false) && !HbpMaySend(false, false, false, true, true, true, false) && !HbpMaySend(true, true, false, true, true, true, false)
                && !HbpMaySend(true, false, true, true, true, true, false) && !HbpMaySend(true, false, false, false, true, true, false) && !HbpMaySend(true, false, false, true, false, true, false)
                && !HbpMaySend(true, false, false, true, true, false, false) && !HbpMaySend(true, false, false, true, true, true, true)
                && HbpDeparts(true, false, float.MaxValue) && HbpDeparts(true, false, 10f) && !HbpDeparts(true, false, 1f) && !HbpDeparts(true, true, 60f) && !HbpDeparts(false, false, 60f);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
