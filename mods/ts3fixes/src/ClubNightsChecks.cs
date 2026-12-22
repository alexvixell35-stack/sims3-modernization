namespace Ts3Fixes
{
    // Harness checks of ClubNights.cs (docs/10902). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ClubchoiceCheck(string what) { return ClbCheck("clubchoice", what, kClbChoice); }
        public static object StayoutCheck(string what) { return ClbCheck("stayout", what, kClbStay); }
        public static object BarlineCheck(string what) { return ClbCheck("barline", what, kClbLine); }
        public static object GroupglassesCheck(string what) { return ClbCheck("groupglasses", what, kClbGlass); }
        public static object BrawlstaffCheck(string what) { return ClbCheck("brawlstaff", what, kClbFight); }
        public static object JampickerCheck(string what) { return ClbCheck("jampicker", what, kClbJam); }

        // would / fixed / errors are three slots in a row
        static object ClbCheck(string sw, string what, int would)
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
            bool rows = ClbRefused(false, false, false, 3) && !ClbRefused(false, false, false, 0) && !ClbRefused(true, false, false, 3) && !ClbRefused(false, false, true, 3) && ClbStays(false, true, false, false) && !ClbStays(true, true, true, true) && !ClbStays(false, false, false, false) && ClbGivesUp(false, 91f, 5f, 90f) && !ClbGivesUp(true, 91f, 5f, 90f) && ClbGivesUp(true, 200f, 91f, 90f) && ClbCalls(4, 2) && !ClbCalls(4, 3);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
