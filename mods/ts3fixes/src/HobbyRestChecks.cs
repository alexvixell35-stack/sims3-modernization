namespace Ts3Fixes
{
    // Harness checks of HobbyRest.cs (docs/8206). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object DancegainstopCheck(string what) { return HreCheck("dancegainstop", what, kHreDance); }
        public static object DrillgnomeCheck(string what) { return HreCheck("drillgnome", what, kHreGnome); }

        // would / fixed / errors are three slots in a row
        static object HreCheck(string sw, string what, int would)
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
            bool rows = HreHeld(1, 0f) && HreHeld(0, 1f) && !HreHeld(0, 0f) && HreNames(null) == null && HreNames(new string[] { "a" }) == null && HreNames(new string[] { "a", kHreWrong })[1] == kHreRight && HreNames(new string[] { "a", kHreWrong })[0] == "a";
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
