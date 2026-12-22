namespace Ts3Fixes
{
    // Harness checks of MermaidAlarms.cs (docs/7002). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MermaidRefillCheck(string what) { return MnaCheck("mermaidrefill", what, kMnaRefill); }
        public static object MermaidTeenAlarmCheck(string what) { return MnaCheck("mermaidteenalarm", what, kMnaTeen); }
        public static object MermaidReactCheck(string what) { return MnaCheck("mermaidreact", what, kMnaReact); }

        // would / fixed / errors are three slots in a row
        static object MnaCheck(string sw, string what, int would)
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
            bool rows = MnaRefill(4, 1, 4) && !MnaRefill(3, 1, 4) && !MnaRefill(4, 4, 4) && MnaRefill(6, 3, 4);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
