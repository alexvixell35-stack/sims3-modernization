namespace Ts3Fixes
{
    // Harness checks of BroadcastReset.cs (docs/12400). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SimbroadcastresetCheck(string what) { return SbrCheck("simbroadcastreset", what, kSbrReset); }
        public static object SimbroadcastoldCheck(string what) { return SbrCheck("simbroadcastold", what, kSbrOld); }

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
            bool rows = SbrEnd(true, true, false, false, false) && !SbrEnd(false, true, false, false, false) && !SbrEnd(true, false, false, false, false) && !SbrEnd(true, true, true, false, false) && !SbrEnd(true, true, false, true, false) && !SbrEnd(true, true, false, false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
