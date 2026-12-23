namespace Ts3Fixes
{
    // Harness checks of WishSwitchKeep.cs (docs/12214). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object WishswitchkeepCheck(string what) { return WskCheck("wishswitchkeep", what, kWskKeep); }
        public static object WishswitchpromisesCheck(string what) { return WskCheck("wishswitchpromises", what, kWskProm); }

        // would / fixed / errors are three slots in a row
        static object WskCheck(string sw, string what, int would)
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
            bool rows = WskMayStore(false, false, false, false) && !WskMayStore(true, false, false, false) && !WskMayStore(false, true, false, false) && !WskMayStore(false, false, true, false) && !WskMayStore(false, false, false, true) && WskProgress(1f, 0) && WskProgress(0f, 1) && !WskProgress(0f, 0) && WskSameWish(5, 5, false) && !WskSameWish(5, 6, false) && !WskSameWish(5, 5, true) && !WskSameWish(0, 0, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
