namespace Ts3Fixes
{
    // Harness checks of TripLoss.cs (docs/12216). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object GenderprefkeepCheck(string what) { return TplCheck("genderprefkeep", what, kTplPref); }
        public static object SelfregnohallCheck(string what) { return TplCheck("selfregnohall", what, kTplReg); }
        public static object DischoldCheck(string what) { return TplCheck("dischold", what, kTplDisc); }

        // would / fixed / errors are three slots in a row
        static object TplCheck(string sw, string what, int would)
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
            bool rows = TplSteps(0, 0, 2, -1) && TplSteps(4, -2, 3, 0) && !TplSteps(4, -2, 0, 0) && !TplSteps(4, -2, -1, 2) && TplMerge(4, -2, 3, 0, true, true) == 3 && TplMerge(4, -2, 3, 0, true, false) == 0 && TplMerge(4, -2, -1, 2, true, true) == 3 && TplMerge(4, -2, -1, 2, true, false) == 0 && TplMerge(4, -2, 0, 0, true, true) == 4 && TplMerge(4, -2, -1, 2, false, true) == -1;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
