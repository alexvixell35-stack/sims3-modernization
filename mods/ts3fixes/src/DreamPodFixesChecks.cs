namespace Ts3Fixes
{
    // Harness checks of DreamPodFixes.cs (docs/8404). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object DreamanimstateCheck(string what) { return DpfCheck("dreamanimstate", what, kDpfAnim); }
        public static object DreamcleanupranCheck(string what) { return DpfCheck("dreamcleanupran", what, kDpfClean); }
        public static object DreamskillneedCheck(string what) { return DpfCheck("dreamskillneed", what, kDpfNeed); }
        public static object PodshieldcountCheck(string what) { return DpfCheck("podshieldcount", what, kDpfShield); }

        // would / fixed / errors are three slots in a row
        static object DpfCheck(string sw, string what, int would)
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
            bool rows = DpfKind(9f, 5f, 2f) == 0 && DpfKind(3f, 5f, 2f) == 1 && DpfKind(1f, 5f, 2f) == 2
                && DpfJumps(0, 0) && DpfJumps(1, 1) && !DpfJumps(2, 2) && !DpfJumps(0, 1) && !DpfJumps(0, 3)
                && DpfMeets(1, 1) && !DpfMeets(-1, 1) && !DpfMeets(0, 1);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
