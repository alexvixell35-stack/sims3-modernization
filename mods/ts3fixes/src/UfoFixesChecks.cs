namespace Ts3Fixes
{
    // Harness checks of UfoFixes.cs (docs/7300). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object UfoAbductLotCheck(string what) { return UfoCheck("ufoabductlot", what, kUfoLot); }
        public static object UfoCrowdOnceCheck(string what) { return UfoCheck("ufocrowdonce", what, kUfoCrowd); }
        public static object UfoUpgradeFlagsCheck(string what) { return UfoCheck("ufoupgradeflags", what, kUfoFlags); }

        // would / fixed / errors are three slots in a row
        static object UfoCheck(string sw, string what, int would)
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
            bool rows = !UfoLeaveAlone(false, false, false, false, true, 3, 11, 15) && UfoLeaveAlone(false, false, false, false, false, 3, 12, 15) && UfoLeaveAlone(true, false, false, true, false, 0, 0, 15) && UfoLeaveAlone(false, true, false, false, true, 1, 0, 15) && UfoLeaveAlone(false, false, true, false, true, 0, 1, 15) && UfoLeaveAlone(false, false, false, true, true, 0, 0, 15);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
