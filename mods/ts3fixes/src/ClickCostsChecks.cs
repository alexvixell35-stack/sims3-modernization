namespace Ts3Fixes
{
    // Harness checks of ClickCosts.cs (docs/12228). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object NearstationCheck(string what) { return ClkCheck("nearstation", what, kClkStation); }
        public static object PhonerefusenoteCheck(string what) { return ClkCheck("phonerefusenote", what, kClkPhone); }
        public static object FreegamenoteCheck(string what) { return ClkCheck("freegamenote", what, kClkGame); }
        public static object SwipetellCheck(string what) { return ClkCheck("swipetell", what, kClkSwipe); }

        // would / fixed / errors are three slots in a row
        static object ClkCheck(string sw, string what, int would)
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
            bool rows = ClkIsRefusal("a", "no", "a", null) && !ClkIsRefusal("b", "no", "a", null) && !ClkIsRefusal("a", "yes", "a", new string[] { "no", null }) && ClkIsRefusal("a", "no", "a", new string[] { "no", null }) && !ClkIsRefusal("a", null, "a", new string[] { null });
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
