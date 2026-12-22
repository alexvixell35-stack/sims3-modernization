namespace Ts3Fixes
{
    // Harness checks of TripHome.cs (docs/10702). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object EarlybuffkeepCheck(string what) { return TrhCheck("earlybuffkeep", what, kTrhBuffs); }
        public static object DropoutcleanCheck(string what) { return TrhCheck("dropoutclean", what, kTrhDrop); }
        public static object EarlyonlyhomeCheck(string what) { return TrhCheck("earlyonlyhome", what, kTrhOnly); }
        public static object TripclockstampCheck(string what) { return TrhCheck("tripclockstamp", what, kTrhStamp); }
        public static object EarlycutoffCheck(string what) { return TrhCheck("earlycutoff", what, kTrhCut); }

        // would / fixed / errors are three slots in a row
        static object TrhCheck(string sw, string what, int would)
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
            bool rows = TrhShift(100, 500, 2000) == 1600 && TrhShift(0, 500, 2000) == 0 && TrhShift(400, 500, 50) == -50 && TrhShiftDay(4, 5, 30) == 29 && TrhShiftDay(-1, 5, 30) == -1 && TrhShiftDay(2, 9, 1) == -1
                && TrhOnlyEarly(0, 1) && !TrhOnlyEarly(1, 1) && !TrhOnlyEarly(0, 0);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
