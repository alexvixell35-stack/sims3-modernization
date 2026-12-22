namespace Ts3Fixes
{
    // Harness checks of TripStart.cs (docs/10701). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object TripwarnrealCheck(string what) { return TstCheck("tripwarnreal", what, kTstWarn); }
        public static object TripnannytellCheck(string what) { return TstCheck("tripnannytell", what, kTstNanny); }
        public static object TripflagfreeCheck(string what) { return TstCheck("tripflagfree", what, kTstFlag); }
        public static object TripplanlastCheck(string what) { return TstCheck("tripplanlast", what, kTstPlan); }
        public static object TripfundstellCheck(string what) { return TstCheck("tripfundstell", what, kTstFunds); }

        // would / fixed / errors are three slots in a row
        static object TstCheck(string sw, string what, int would)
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
            bool rows = TstNannyNeeded(0, 1, 0) && TstNannyNeeded(0, 0, 1) && !TstNannyNeeded(1, 1, 1) && !TstNannyNeeded(0, 0, 0) && TstLeftOver(true, false, 1) && !TstLeftOver(true, false, 0) && !TstLeftOver(true, true, 5) && !TstLeftOver(false, false, 5)
                && TstSlot(new int[] { 3, 5, 8 }, 5) == 1 && TstSlot(new int[] { 3, 5, 8 }, 7) == 1 && TstSlot(new int[] { 3, 5, 8 }, 1) == 0;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
