namespace Ts3Fixes
{
    // Harness checks of CarpoolRides.cs (docs/9301). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object RidehomevehCheck(string what) { return CprCheck("ridehomeveh", what, kCprHome); }
        public static object TeenjobcarpoolCheck(string what) { return CprCheck("teenjobcarpool", what, kCprTeen); }
        public static object SchoolbusskipCheck(string what) { return CprCheck("schoolbusskip", what, kCprSkip); }

        // would / fixed / errors are three slots in a row
        static object CprCheck(string sw, string what, int would)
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
            bool rows = CprRide(true, true, false) == 0 && CprRide(true, false, false) == 1 && CprRide(true, false, true) == 2 && CprRide(false, false, true) == 2 && CprRide(false, false, false) == 0;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
