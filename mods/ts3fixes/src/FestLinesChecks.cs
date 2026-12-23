namespace Ts3Fixes
{
    // Harness checks of FestLines.cs (docs/12312). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MinifridgelineCheck(string what) { return FsqCheck("minifridgeline", what, kFsqFridge, FsqLeftover(true, false) && !FsqLeftover(true, true) && !FsqLeftover(false, false)); }
        public static object DesklineCheck(string what) { return FsqCheck("deskline", what, kFsqDesk, FsqLeftover(true, false) && !FsqLeftover(false, false)); }
        public static object TicketdoubleCheck(string what) { return FsqCheck("ticketdouble", what, kFsqTicket, FsqTooMany(false, true, 10, 2f) == 10 && FsqTooMany(true, true, 10, 2f) == 0 && FsqTooMany(false, false, 10, 2f) == 0); }
        public static object FacepainttripCheck(string what) { return FsqCheck("facepainttrip", what, kFsqPaint, sFsqPaintTimers != null); }

        // would / fixed / errors are three slots in a row
        static object FsqCheck(string sw, string what, int would, bool rows)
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
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
