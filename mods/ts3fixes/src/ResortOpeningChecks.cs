namespace Ts3Fixes
{
    // Harness checks of ResortOpening.cs (docs/9802). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ResortcloseownerCheck(string what) { return ZcoCheck("resortcloseowner", what, kZcoClose); }
        public static object ResortreopenCheck(string what) { return ZcoCheck("resortreopen", what, kZcoOpen); }
        public static object ResortvaluefreshCheck(string what) { return ZcoCheck("resortvaluefresh", what, kZcoValue); }
        public static object ResortextendpriceCheck(string what) { return ZcoCheck("resortextendprice", what, kZcoExtend); }
        public static object ResortnocapacityCheck(string what) { return ZcoCheck("resortnocapacity", what, kZcoRoom); }
        public static object ResortbuffetservedCheck(string what) { return ZcoCheck("resortbuffetserved", what, kZcoTable); }
        public static object TowerpetalsCheck(string what) { return ZcoCheck("towerpetals", what, kZcoPetals); }

        // would / fixed / errors are three slots in a row
        static object ZcoCheck(string sw, string what, int would)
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
            bool rows = ZcoGroupPrice(100, 4) == 400 && ZcoGroupPrice(100, 1) == 100 && ZcoGroupPrice(0, 4) == 0 && ZcoFree(new bool[] { false, true, true }, new bool[] { false, true, false }) == 2
                && ZcoFree(new bool[] { false, true }, new bool[] { false, true }) == -1;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
