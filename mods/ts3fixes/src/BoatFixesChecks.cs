namespace Ts3Fixes
{
    // Harness checks of BoatFixes.cs (docs/8300). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object RowboatseatCheck(string what) { return BtfCheck("rowboatseat", what, kBtfSeat); }
        public static object BoatgetinflagCheck(string what) { return BtfCheck("boatgetinflag", what, kBtfFlag); }
        public static object BoatstowfreeCheck(string what) { return BtfCheck("boatstowfree", what, kBtfStow); }
        public static object WaterskiqueuedCheck(string what) { return BtfCheck("waterskiqueued", what, kBtfSki); }
        public static object WaterskistandinCheck(string what) { return BtfCheck("waterskistandin", what, kBtfHelm); }
        public static object HbentryplaceCheck(string what) { return BtfCheck("hbentryplace", what, kBtfEntry); }
        public static object HbautopilotloadCheck(string what) { return BtfCheck("hbautopilotload", what, kBtfAuto); }

        // would / fixed / errors are three slots in a row
        static object BtfCheck(string sw, string what, int would)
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
            bool rows = BtfSeat(2, true, false, true) == 3 && BtfSeat(2, false, true, true) == 4 && BtfSeat(2, false, false, true) == 0 && BtfSeat(3, false, false, true) == 2
                && BtfStale(true, false, true) && !BtfStale(true, true, true) && !BtfStale(true, false, false) && !BtfStale(false, false, true)
                && BtfFree(false, true, true, true) && !BtfFree(true, true, true, true) && !BtfFree(false, true, false, true) && !BtfFree(false, true, true, false)
                && BtfDead(true, false, false, false) && !BtfDead(true, true, false, false) && !BtfDead(true, false, true, false) && !BtfDead(true, false, false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
