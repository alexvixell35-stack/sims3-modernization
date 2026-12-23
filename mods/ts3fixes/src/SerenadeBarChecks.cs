namespace Ts3Fixes
{
    // Harness checks of SerenadeBar.cs (docs/12211). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SerenadenoiseCheck(string what) { return SbrqCheck("serenadenoise", what, kSbrqNoise); }
        public static object BarcountersCheck(string what) { return SbrqCheck("barcounters", what, kSbrqBar); }

        // would / fixed / errors are three slots in a row
        static object SbrqCheck(string sw, string what, int would)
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
            bool rows = SbrqLeft(true, false, false) && !SbrqLeft(false, false, false) && !SbrqLeft(true, true, false) && !SbrqLeft(true, false, true) && SbrqCut(true, true) && !SbrqCut(true, false) && !SbrqCut(false, true) && SbrqAskCounters(false, true) && !SbrqAskCounters(true, true) && !SbrqAskCounters(false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
