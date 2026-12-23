namespace Ts3Fixes
{
    // Harness checks of SerenadeBar.cs (docs/12211). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SerenadenoiseCheck(string what) { return SbrCheck("serenadenoise", what, kSbrNoise); }
        public static object BarcountersCheck(string what) { return SbrCheck("barcounters", what, kSbrBar); }

        // would / fixed / errors are three slots in a row
        static object SbrCheck(string sw, string what, int would)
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
            bool rows = SbrLeft(true, false, false) && !SbrLeft(false, false, false) && !SbrLeft(true, true, false) && !SbrLeft(true, false, true) && SbrAskCounters(false, true) && !SbrAskCounters(true, true) && !SbrAskCounters(false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
