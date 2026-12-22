namespace Ts3Fixes
{
    // Harness checks of FutureTrips.cs (docs/11401). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object TripquestlaterCheck(string what) { return FtpCheck("tripquestlater", what, kFtpQuest); }
        public static object FuturehomefallbackCheck(string what) { return FtpCheck("futurehomefallback", what, kFtpHome); }
        public static object RidemodecarryCheck(string what) { return FtpCheck("ridemodecarry", what, kFtpRide); }
        public static object PortalcellsCheck(string what) { return FtpCheck("portalcells", what, kFtpCells); }
        public static object PortalonCheck(string what) { return FtpCheck("portalon", what, kFtpOn); }

        // would / fixed / errors are three slots in a row
        static object FtpCheck(string sw, string what, int would)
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
            bool rows = FtpMode(true, false, false) == 1 && FtpMode(false, true, false) == 2 && FtpMode(false, false, true) == 4 && FtpMode(false, false, false) == 0
                && FtpMore(true, true, 4, false, false, false) && !FtpMore(false, true, 4, false, false, false) && !FtpMore(true, false, 4, false, false, false) && !FtpMore(true, true, 0, false, false, false)
                && !FtpMore(true, true, 4, true, false, false) && !FtpMore(true, true, 4, false, true, false) && !FtpMore(true, true, 4, false, false, true) && UrnRows();
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
