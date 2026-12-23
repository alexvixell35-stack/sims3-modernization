namespace Ts3Fixes
{
    // Harness checks of Complaints4.cs (docs/12244). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object RoachunreachableCheck(string what) { return CmfCheck("roachunreachable", what, kCmfRoach); }
        public static object SnackpaidCheck(string what) { return CmfCheck("snackpaid", what, kCmfSnack); }
        public static object FamekeepCheck(string what) { return CmfCheck("famekeep", what, kCmfFame); }

        // would / fixed / errors are three slots in a row
        static object CmfCheck(string sw, string what, int would)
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
            bool rows = !CmfGiveUp(4) && CmfGiveUp(5) && CmfPaid(100, 90, 10) == 10 && CmfPaid(100, 95, 10) == 5 && CmfPaid(100, 100, 10) == 0 && CmfPaid(100, 40, 10) == 10 && CmfPaid(90, 100, 10) == 0;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
