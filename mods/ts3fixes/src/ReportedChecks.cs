namespace Ts3Fixes
{
    // Harness checks of Reported.cs (docs/12210). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object HuntedsourceCheck(string what) { return RpcCheck("huntedsource", what, kRptHunt); }
        public static object GemcutemptyCheck(string what) { return RpcCheck("gemcutempty", what, kRptGem); }
        public static object ConsoleonlineCheck(string what) { return RpcCheck("consoleonline", what, kRptGame); }

        // would / fixed / errors are three slots in a row
        static object RpcCheck(string sw, string what, int would)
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
            bool rows = RptStale(false, true, true) && RptStale(true, false, false) && !RptStale(true, true, false) && !RptStale(true, false, true) && RptEmpty("") && !RptEmpty(null) && !RptEmpty("Heart") && RptLeftOnline(true, 0, false) && !RptLeftOnline(true, 1, false) && !RptLeftOnline(true, 0, true) && !RptLeftOnline(false, 0, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
