namespace Ts3Fixes
{
    // Harness checks of DescendantFixes.cs (docs/8401). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object DescwealthkeepCheck(string what) { return FdhCheck("descwealthkeep", what, kFdhWealth); }
        public static object DescalmanacsafeCheck(string what) { return FdhCheck("descalmanacsafe", what, kFdhSafe); }
        public static object DescoccultkeepCheck(string what) { return FdhCheck("descoccultkeep", what, kFdhOccult); }
        public static object DescemptyhomeCheck(string what) { return FdhCheck("descemptyhome", what, kFdhEmpty); }
        public static object DescleaveoldhomeCheck(string what) { return FdhCheck("descleaveoldhome", what, kFdhOld); }
        public static object DeschomebandsCheck(string what) { return FdhCheck("deschomebands", what, kFdhBands); }

        // would / fixed / errors are three slots in a row
        static object FdhCheck(string sw, string what, int would)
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
            bool rows = sFdData != null && sFdInfos != null && sFdhGone != null && FdhBand(30000, new int[] { 5, 10, 20000, 40000, 80, 160000, 1, 1, 1, 2360000 }, FdhShift(new int[] { 2, 3, 5, 9 })) == 1 && FdhBand(200000, new int[] { 5, 10, 20000, 40000, 80, 160000, 1, 1, 1, 2360000 }, FdhShift(new int[] { 2, 3, 5, 9 })) == 3
                && FdhBand(200000, new int[] { 5, 10, 20000, 40000, 80, 160000, 1, 1, 1, 2360000 }, new int[] { 2, 3, 5, 9 }) == 2
                && FdhLeft(true, true, false) && !FdhLeft(true, true, true) && !FdhLeft(true, false, false) && !FdhLeft(false, true, false)
                && FdhRoll(true, true, false) && FdhRoll(true, false, true) && !FdhRoll(false, true, true) && !FdhRoll(true, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
