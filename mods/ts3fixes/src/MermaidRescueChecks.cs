namespace Ts3Fixes
{
    // Harness checks of MermaidRescue.cs (docs/7003). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MermaidNoDrownCheck(string what) { return MrsCheck("mermaidnodrown", what, kMrsDrown); }
        public static object RehydrateFlagCheck(string what) { return MrsCheck("rehydrateflag", what, kMrsFlag); }
        public static object SkiSwimStateCheck(string what) { return MrsCheck("skiswimstate", what, kMrsSki); }
        public static object SignalMermaidHomeCheck(string what) { return MrsCheck("signalmermaidhome", what, kMrsSignal); }

        // would / fixed / errors are three slots in a row
        static object MrsCheck(string sw, string what, int would)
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
            bool rows = MrsStuck(true, false) && !MrsStuck(true, true) && !MrsStuck(false, false) && MrsAdrift(true, false, false) && !MrsAdrift(true, true, false) && !MrsAdrift(true, false, true) && !MrsAdrift(false, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
