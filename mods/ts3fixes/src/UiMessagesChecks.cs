namespace Ts3Fixes
{
    // Harness checks of UiMessages.cs (docs/10500). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object TnsqueueCheck(string what) { return UmgCheck("tnsqueue", what, kUmgQueue); }
        public static object TnsclickinvCheck(string what) { return UmgCheck("tnsclickinv", what, kUmgClick); }

        // would / fixed / errors are three slots in a row
        static object UmgCheck(string sw, string what, int would)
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
            bool rows = UmgPlayerClosed(false, false) && !UmgPlayerClosed(true, false) && !UmgPlayerClosed(false, true) && UmgNextTab(2, new int[] { 1, 0, 1 }) == 2
                && UmgNextTab(2, new int[] { 1, 1, 0 }) == 0 && UmgNextTab(0, new int[] { 0, 0, 0 }) == -1 && UmgNextTab(7, new int[] { 0, 1 }) == 1;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
