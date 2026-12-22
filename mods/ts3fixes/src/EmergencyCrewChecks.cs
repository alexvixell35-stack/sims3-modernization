namespace Ts3Fixes
{
    // Harness checks of EmergencyCrew.cs (docs/9400). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object EmergencyfirstCheck(string what) { return EcrCheck("emergencyfirst", what, kEcrFirst); }
        public static object FirecrewCheck(string what) { return EcrCheck("firecrew", what, kEcrCrew); }
        public static object BurglarwaitcopCheck(string what) { return EcrCheck("burglarwaitcop", what, kEcrWait); }
        public static object FirefighterwalkCheck(string what) { return EcrCheck("firefighterwalk", what, kEcrWalk); }
        public static object FirefinetwiceCheck(string what) { return EcrCheck("firefinetwice", what, kEcrFine); }

        // would / fixed / errors are three slots in a row
        static object EcrCheck(string sw, string what, int would)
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
            bool rows = EcrMore(9, 4, 1, 5) && EcrMore(9, 4, 2, 5) && !EcrMore(9, 4, 3, 5) && !EcrMore(4, 4, 1, 5) && !EcrMore(99, 4, 5, 5) && !EcrMore(9, 0, 1, 5) && EcrRoundAfter(2, 5) == 4 && EcrRoundAfter(7, 5) == 5;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
