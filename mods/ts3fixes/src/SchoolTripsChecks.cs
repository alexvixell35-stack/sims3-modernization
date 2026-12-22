namespace Ts3Fixes
{
    // Harness checks of SchoolTrips.cs (docs/12202). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object FieldtripendCheck(string what) { return SctCheck("fieldtripend", what, kSctTrip); }
        public static object FailwarnparentCheck(string what) { return SctCheck("failwarnparent", what, kSctWarn); }

        // would / fixed / errors are three slots in a row
        static object SctCheck(string sw, string what, int would)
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
            bool rows = !SctOver(10f, 15f, 6f) && !SctOver(15.5f, 15f, 6f) && SctOver(16f, 15f, 6f) && SctOver(2f, 15f, 6f) && SctOver(8.5f, 15f, 6f) && !SctOver(9f, 15f, 6f);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
