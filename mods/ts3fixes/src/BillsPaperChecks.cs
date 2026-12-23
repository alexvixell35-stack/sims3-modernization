namespace Ts3Fixes
{
    // Harness checks of BillsPaper.cs (docs/12273). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BillgoneCheck(string what) { return BpqCheck("billgone", what, kBpqGone); }
        public static object BillputawayCheck(string what) { return BpqCheck("billputaway", what, kBpqAway); }
        public static object PaperbackCheck(string what) { return BpqCheck("paperback", what, kBpqPaper); }
        public static object MailemptyCheck(string what) { return BpqCheck("mailempty", what, kBpqMail); }

        // would / fixed / errors are three slots in a row
        static object BpqCheck(string sw, string what, int would)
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
            bool rows = BpqPending(true, false, false, false) && !BpqPending(true, false, false, true) && BpqPending(false, true, true, false)
                && !BpqPending(false, true, false, false) && !BpqPending(false, true, true, true) && !BpqPending(false, false, false, false)
                && BpqLost(true, false, true, false) && !BpqLost(false, false, true, false) && !BpqLost(true, true, true, false)
                && !BpqLost(true, false, false, false) && !BpqLost(true, false, true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
