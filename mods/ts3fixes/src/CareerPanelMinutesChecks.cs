namespace Ts3Fixes
{
    // Harness checks of CareerPanelMinutes.cs (docs/11604). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CareerminutestackCheck(string what) { return CpmCheck("careerminutestack", what, kCpmMinute); }
        public static object CareerarrowsCheck(string what) { return CpmCheck("careerarrows", what, kCpmArrow); }

        // would / fixed / errors are three slots in a row
        static object CpmCheck(string sw, string what, int would)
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
            bool rows = CpmTooMany(3, true) == 2 && CpmTooMany(1, true) == 0 && CpmTooMany(0, true) == 0 && CpmTooMany(1, false) == 1 && CpmTooMany(0, false) == 0;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
