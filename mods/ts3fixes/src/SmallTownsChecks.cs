namespace Ts3Fixes
{
    // Harness checks of SmallTowns.cs (docs/12140). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object NocityhallrewardCheck(string what) { return OddCheck("nocityhallreward", what, kOddReward); }
        public static object NoschoolgraduateCheck(string what) { return OddCheck("noschoolgraduate", what, kOddSchool); }

        // would / fixed / errors are three slots in a row
        static object OddCheck(string sw, string what, int would)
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
            bool rows = OddGive(0, true) && !OddGive(1, true) && !OddGive(0, false) && OddDue(true, true, false, false) && !OddDue(false, true, false, false) && !OddDue(true, false, false, false) && !OddDue(true, true, true, false) && !OddDue(true, true, false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
