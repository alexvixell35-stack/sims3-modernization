namespace Ts3Fixes
{
    // Harness checks of StationFixes.cs (docs/7701). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SubwayDestGoneCheck(string what) { return StnCheck("subwaydestgone", what, 66020); }
        public static object StationUnsubCheck(string what) { return StnCheck("stationunsub", what, 66023); }
        public static object SubwayCarryCheck(string what) { return StnCheck("subwaycarry", what, 66026); }
        public static object SubwayWaitCheck(string what) { return StnCheck("subwaywait", what, 66029); }
        public static object StationCheckFastCheck(string what) { return StnCheck("stationcheckfast", what, 66032); }

        // would / fixed / errors are three slots in a row
        static object StnCheck(string sw, string what, int would)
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
            bool rows = StnNoStation(false, 0f, false, false, 5, 0f, 100f, 10f) && !StnNoStation(true, 0f, false, false, 2, 100f, 100f, 10f) && StnNoStation(true, 0f, true, false, 2, 0f, 0f, 10f) && StnNoStation(true, 0f, false, true, 2, 0f, 0f, 10f) && StnNoStation(true, 0f, false, false, 1, 0f, 0f, 10f) && StnNoStation(true, 0f, false, false, 2, 111f, 100f, 10f) && !StnLeave(true, false, false, 99f, 60f, 3f) && !StnLeave(false, true, false, 99f, 60f, 3f) && StnLeave(false, false, false, 60f, 60f, 3f) && !StnLeave(false, false, true, 60f, 60f, 3f) && StnLeave(false, false, true, 180f, 60f, 3f);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
