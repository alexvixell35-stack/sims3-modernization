namespace Ts3Fixes
{
    // Harness checks of CareerNews.cs (docs/11801). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object RaidnoticeCheck(string what) { return CnwCheck("raidnotice", what, kCnwRaid); }
        public static object StrangernotesCheck(string what) { return CnwCheck("strangernotes", what, kCnwNote); }
        public static object SwdaycareemptyCheck(string what) { return CnwCheck("swdaycareempty", what, kCnwCare); }

        // would / fixed / errors are three slots in a row
        static object CnwCheck(string sw, string what, int would)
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
            bool rows = CnwTell(true, true) && !CnwTell(true, false) && !CnwTell(false, true) && CnwNeedsSim("RaidCriminals") && CnwNeedsSim("UnlockImpressiveStory") && !CnwNeedsSim("UnlockPoliceCar") && !CnwNeedsSim(null);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
