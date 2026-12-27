namespace Ts3Fixes
{
    // Harness checks of WitchWands.cs (docs/6202). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object WandAttemptKeepCheck(string what) { return WwCheck("wandattemptkeep", what, kWakWould); }
        public static object DuelTopicCheck(string what) { return WwCheck("dueltopic", what, kDutWould); }
        public static object FireplaceWandCheck(string what) { return WwCheck("fireplacewand", what, kFpwWould); }
        public static object FavWandKeepCheck(string what) { return WwCheck("favwandkeep", what, kFwkWould); }
        public static object BeanLuckCheck(string what) { return WwCheck("beanluck", what, kBnlWould); }

        // would / fixed / errors are three slots in a row
        static object WwCheck(string sw, string what, int would)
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
            bool rows = WakTook(true, false, true, false) && WakTook(false, true, true, false) && WakTook(false, false, false, false) && !WakTook(false, false, true, false) && !WakTook(false, false, false, true)
                && FpwOut(false, true, false) && FpwOut(false, false, true) && !FpwOut(true, true, true) && !FpwOut(false, false, false)
                && FwkLost(false, false) && FwkLost(true, true) && !FwkLost(true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
