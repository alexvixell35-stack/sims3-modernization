namespace Ts3Fixes
{
    // Harness checks of WitchBrooms.cs (docs/6200). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BroomStandLinkCheck(string what) { return WbCheck("broomstandlink", what, kBslWould); }
        public static object ArenaBroomOwnerCheck(string what) { return WbCheck("arenabroomowner", what, kAboWould); }
        public static object ArenaTipOwnerCheck(string what) { return WbCheck("arenatipowner", what, kAtoWould); }
        public static object ArenaSwitchWatchCheck(string what) { return WbCheck("arenaswitchwatch", what, kAswWould); }
        public static object BroomLotCountCheck(string what) { return WbCheck("broomlotcount", what, kBlcWould); }
        public static object WitchCureCleanCheck(string what) { return WbCheck("witchcureclean", what, kWccqWould); }

        // would / fixed / errors are three slots in a row
        static object WbCheck(string sw, string what, int would)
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
            bool rows = BslAct(false, false, true, false) == 2 && BslAct(true, false, true, true) == 0 && BslAct(true, false, false, false) == 0
                && BslAct(true, true, false, false) == 1 && BslAct(true, true, true, false) == 2 && BslAct(false, false, false, true) == 0
                && AtoOwns(true, true) && AtoOwns(false, false) && !AtoOwns(false, true)
                && AswMissing(2, false, false, true) && !AswMissing(1, false, false, true) && !AswMissing(2, true, false, true) && !AswMissing(2, false, true, true) && !AswMissing(2, false, false, false)
                && BlcCounts(true, true, true, false) && !BlcCounts(true, false, true, false) && !BlcCounts(true, true, false, false) && !BlcCounts(true, true, true, true) && BlcCounts(false, false, true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
