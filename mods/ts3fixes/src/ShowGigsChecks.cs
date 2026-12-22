namespace Ts3Fixes
{
    // Harness checks of ShowGigs.cs (docs/8601). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SteadygigownerCheck(string what) { return SgsCheck("steadygigowner", what, kSgsOwner); }
        public static object SteadygigvenueCheck(string what) { return SgsCheck("steadygigvenue", what, kSgsVenue); }
        public static object SteadygigdayCheck(string what) { return SgsCheck("steadygigday", what, kSgsDay); }
        public static object SteadygigskipCheck(string what) { return SgsCheck("steadygigskip", what, kSgsSkip); }
        public static object SteadygigtimeCheck(string what) { return SgsCheck("steadygigtime", what, kSgsTime); }
        public static object GigoldalarmCheck(string what) { return SgsCheck("gigoldalarm", what, kSgsAlarm); }
        public static object StagelayoutownCheck(string what) { return SgsCheck("stagelayoutown", what, kSgsLayout); }
        public static object GigtravelkeepCheck(string what) { return SgsCheck("gigtravelkeep", what, kSgsTrip); }

        // would / fixed / errors are three slots in a row
        static object SgsCheck(string sw, string what, int would)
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
            bool rows = SgsTooEarly(4f, 1f) && !SgsTooEarly(1f, 1f) && !SgsTooEarly(-0.25f, -0.25f) && SgsTooEarly(2.75f, -0.25f) && SgsRound() ;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
