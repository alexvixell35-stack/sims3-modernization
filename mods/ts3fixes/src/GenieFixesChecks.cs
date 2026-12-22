namespace Ts3Fixes
{
    // Harness checks of GenieFixes.cs (docs/7201). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object EnsorcelHomeKeepCheck(string what) { return GeCheck("ensorcelhomekeep", what, kGeHome); }
        public static object GeniePanelCheck(string what) { return GeCheck("geniepanel", what, kGePanel); }
        public static object GenieCureSkinCheck(string what) { return GeCheck("geniecureskin", what, kGeSkin); }
        public static object GenieRunClampCheck(string what) { return GeCheck("genierunclamp", what, kGeRun); }

        // would / fixed / errors are three slots in a row
        static object GeCheck(string sw, string what, int would)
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
            bool rows = GeShade(0.4f, 0.68f) == 0.4f && GeShade(0f, 0.3f) == 0.3f && GeShade(0f, 0.68f) == 0f && !GeFree(null);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
