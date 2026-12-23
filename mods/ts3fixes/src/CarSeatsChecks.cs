namespace Ts3Fixes
{
    // Harness checks of CarSeats.cs (docs/9300). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object GroupcarseatsCheck(string what) { return CstCheck("groupcarseats", what, kCstSeats); }
        public static object GroupcarsecondCheck(string what) { return CstCheck("groupcarsecond", what, kCstSecond); }
        public static object VehrespecttripCheck(string what) { return CstCheck("vehrespecttrip", what, kCstTrip); }
        public static object GroupfollowbackCheck(string what) { return CstCheck("groupfollowback", what, kCstBack); }

        // would / fixed / errors are three slots in a row
        static object CstCheck(string sw, string what, int would)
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
            bool rows = CstRank(3, 2, true) > CstRank(1, 2, false) && CstRank(3, 2, false) > CstRank(3, 2, true) && CstRank(3, 0, false) > CstRank(1, 0, true)
                && CstIs(CstSplit(1, new int[] { 3, 0, -1 }, 3), 0, 0, -1) && CstIs(CstSplit(3, new int[] { 3, 0, -1 }, 3), -1, -1, -1) && CstIs(CstSplit(1, new int[] { 0, 0, 0, 0 }, 3), 0, 0, 0, -1)
                && CstIs(CstSplit(1, new int[] { -1, -1 }, 3), -1, 1) && CstIs(CstSplit(0, new int[] { 1, 0, -1 }, 3), 0, 0, 2)
                && CstLostStep(true, false, true, false, false, false, false, 0, 3) == 1 && CstLostStep(true, false, false, true, false, false, false, 2, 3) == 1 && CstLostStep(true, false, false, false, false, false, false, 0, 3) == 2
                && CstLostStep(true, true, true, true, false, false, false, 0, 3) == 2 && CstLostStep(true, false, true, false, false, true, false, 1, 3) == 0 && CstLostStep(true, false, true, false, false, false, true, 0, 3) == 0
                && CstLostStep(true, false, true, false, false, false, false, 3, 3) == 2 && CstLostStep(true, false, true, false, true, false, false, 0, 3) == 2 && PlcRows();
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + " " + PlcState() + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
