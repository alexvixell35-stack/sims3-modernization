namespace Ts3Fixes
{
    // Harness checks of MoneyTree.cs (docs/12200). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MoneytreeseedCheck(string what) { return MtrCheck("moneytreeseed", what, kMtrSeed); }
        public static object MoneytreestuckCheck(string what) { return MtrCheck("moneytreestuck", what, kMtrStuck); }

        // would / fixed / errors are three slots in a row
        static object MtrCheck(string sw, string what, int would)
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
            bool rows = MtrIsStuck(true, true, true, false, false) && !MtrIsStuck(false, true, true, false, false) && !MtrIsStuck(true, false, true, false, false) && !MtrIsStuck(true, true, false, false, false) && !MtrIsStuck(true, true, true, true, false) && !MtrIsStuck(true, true, true, false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
