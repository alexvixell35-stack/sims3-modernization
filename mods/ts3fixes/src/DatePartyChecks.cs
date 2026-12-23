namespace Ts3Fixes
{
    // Harness checks of DateParty.cs (docs/12230). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PartybuffstayCheck(string what) { return DatCheck("partybuffstay", what, kDatBuff); }
        public static object DateownleaveCheck(string what) { return DatCheck("dateownleave", what, kDatOwn); }
        public static object DatehalfresultCheck(string what) { return DatCheck("datehalfresult", what, kDatHalf); }
        public static object DateageupCheck(string what) { return DatCheck("dateageup", what, kDatAge); }
        public static object PartyswitchlotCheck(string what) { return DatCheck("partyswitchlot", what, kDatLot); }

        // would / fixed / errors are three slots in a row
        static object DatCheck(string sw, string what, int would)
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
            bool rows = DatOwn(true, true, true, false) && DatOwn(true, true, false, true) && !DatOwn(true, true, false, false) && !DatOwn(false, true, true, false) && !DatOwn(true, false, true, false) && DatGood(1) && !DatGood(0) && !DatGood(-1) && DatHalf(true, false, true, -1) && !DatHalf(true, true, true, -1) && !DatHalf(true, false, true, 0) && !DatHalf(false, false, true, -1);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
