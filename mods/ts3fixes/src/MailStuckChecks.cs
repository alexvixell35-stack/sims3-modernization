namespace Ts3Fixes
{
    // Harness checks of MailStuck.cs (docs/12201). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MailgonesenderCheck(string what) { return MstCheck("mailgonesender", what, kMstGone); }
        public static object MailleftoverCheck(string what) { return MstCheck("mailleftover", what, kMstLeft); }
        public static object ThankyoulistCheck(string what) { return MstCheck("thankyoulist", what, kMstThank); }

        // would / fixed / errors are three slots in a row
        static object MstCheck(string sw, string what, int would)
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
            bool rows = MstFails(true, true, false, false) && MstFails(true, false, true, false) && !MstFails(true, true, true, true) && MstFails(false, false, true, false) && MstFails(false, true, false, true) && !MstFails(false, true, false, false) && MstUseCopy(2, 0) && !MstUseCopy(2, 2) && !MstUseCopy(1, 2);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
