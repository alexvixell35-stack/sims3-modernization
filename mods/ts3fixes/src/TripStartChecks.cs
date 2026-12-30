namespace Ts3Fixes
{
    // Harness checks of TripStart.cs (docs/10701). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object TripwarnrealCheck(string what) { return TstcsiCheck("tripwarnreal", what, kTstcsiWarn); }
        public static object TripnannytellCheck(string what) { return TstcsiCheck("tripnannytell", what, kTstcsiNanny); }
        public static object TripflagfreeCheck(string what) { return TstcsiCheck("tripflagfree", what, kTstcsiFlag); }
        public static object TripplanlastCheck(string what) { return TstcsiCheck("tripplanlast", what, kTstcsiPlan); }
        public static object TripfundstellCheck(string what) { return TstcsiCheck("tripfundstell", what, kTstcsiFunds); }

        // would / fixed / errors are three slots in a row
        static object TstcsiCheck(string sw, string what, int would)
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
            bool rows = TstcsiNannyNeeded(0, 1, 0) && TstcsiNannyNeeded(0, 0, 1) && !TstcsiNannyNeeded(1, 1, 1) && !TstcsiNannyNeeded(0, 0, 0) && TstcsiLeftOver(true, false, 1) && !TstcsiLeftOver(true, false, 0) && !TstcsiLeftOver(true, true, 5) && !TstcsiLeftOver(false, false, 5)
                && TstcsiSlot(new int[] { 3, 5, 8 }, 5) == 1 && TstcsiSlot(new int[] { 3, 5, 8 }, 7) == 1 && TstcsiSlot(new int[] { 3, 5, 8 }, 1) == 0;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
