namespace Ts3Fixes
{
    // Harness checks of PhoneDates.cs (docs/12279). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object DatenowordCheck(string what) { return DtbCheck("datenoword", what, kDtbWord); }
        public static object DatetripcancelCheck(string what) { return DtbCheck("datetripcancel", what, kDtbTrip); }
        public static object DatemovingonCheck(string what) { return DtbCheck("datemovingon", what, kDtbMove); }
        public static object HostoutsidestuckCheck(string what) { return DtbCheck("hostoutsidestuck", what, kDtbHost); }
        public static object JamcancelstayCheck(string what) { return DtbCheck("jamcancelstay", what, kDtbJam); }

        // would / fixed / errors are three slots in a row
        static object DtbCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                if (would == kDtbHost)
                    line += "; chats outside: well " + c[kDtbEnds] + ", no way to the host " + c[kDtbEnds + 1] + ", by the player " + c[kDtbEnds + 2] + ", otherwise " + c[kDtbEnds + 3];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = DtbSilent(true, false, false, true, false) && DtbSilent(true, false, false, false, false) && DtbSilent(true, false, true, false, false)
                && !DtbSilent(true, false, true, true, false) && !DtbSilent(true, false, true, false, true) && !DtbSilent(true, true, false, true, false) && !DtbSilent(false, false, false, true, false)
                && DtbStuck(false, true, true, true, false, false) && !DtbStuck(true, true, true, true, false, false) && !DtbStuck(false, false, true, true, false, false)
                && !DtbStuck(false, true, false, true, false, false) && !DtbStuck(false, true, true, false, false, false) && !DtbStuck(false, true, true, true, true, false) && !DtbStuck(false, true, true, true, false, true) && PlcRows();
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + " " + PlcState() + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
