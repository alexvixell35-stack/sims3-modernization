namespace Ts3Fixes
{
    // Harness checks of LateNightFixes.cs (docs/7703). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object WithPickerCheck(string what) { return LnCheck("withpicker", what, 66100); }
        public static object VisitHostAdultCheck(string what) { return LnCheck("visithostadult", what, 66103); }
        public static object ProprietorOutfitCheck(string what) { return LnCheck("proprietoroutfit", what, 66106); }

        // would / fixed / errors are three slots in a row
        static object LnCheck(string sw, string what, int would)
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
            bool rows = LnPlace(new bool[] { true, false }) == 0 && LnPlace(new bool[] { false, true, false }) == 1 && LnPlace(new bool[] { false, true }) == -1 && LnPlace(new bool[] { false, false }) == -1 && LnPlace(new bool[] { false }) == -1;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
