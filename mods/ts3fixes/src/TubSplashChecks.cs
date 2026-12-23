namespace Ts3Fixes
{
    // Harness checks of TubSplash.cs (docs/12263). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SplashreactCheck(string what) { return HtsCheck("splashreact", what, kHtsSplash); }
        public static object SplashreactautoCheck(string what) { return HtsCheck("splashreactauto", what, kHtsAuto); }
        public static object TubteenlotCheck(string what) { return HtsCheck("tubteenlot", what, kHtsTeen); }
        public static object TubaskfullCheck(string what) { return HtsCheck("tubaskfull", what, kHtsAsk); }

        // would / fixed / errors are three slots in a row
        static object HtsCheck(string sw, string what, int would)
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
            bool rows = HtsReacts(false, false, false, true) && !HtsReacts(true, false, false, true) && !HtsReacts(false, false, false, false)
                && HtsReacts(false, true, true, true) && !HtsReacts(false, true, false, true) && !HtsReacts(false, true, true, false)
                && HtsAdded(true, false, false) && !HtsAdded(true, false, true) && !HtsAdded(true, true, false) && !HtsAdded(false, false, false)
                && HtsSwitch(false) == "splashreact" && HtsSwitch(true) == "splashreactauto"
                && HtsMissed(true, true, false) && !HtsMissed(true, true, true) && !HtsMissed(true, false, false) && !HtsMissed(false, true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
