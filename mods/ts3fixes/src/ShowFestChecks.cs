namespace Ts3Fixes
{
    // Harness checks of ShowFest.cs (docs/8605). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ProprietorjuiceCheck(string what) { return SfsCheck("proprietorjuice", what, kSfsJuice); }
        public static object GroupticketsCheck(string what) { return SfsCheck("grouptickets", what, kSfsTicket); }
        public static object SimfestcrowdCheck(string what) { return SfsCheck("simfestcrowd", what, kSfsCrowd); }
        public static object PerformerjobsCheck(string what) { return SfsCheck("performerjobs", what, kSfsJobs); }

        // would / fixed / errors are three slots in a row
        static object SfsCheck(string sw, string what, int would)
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
            bool rows = SfsWhom(2, 5) == 0 && SfsWhom(0, 5) == 1 && SfsWhom(0, 0) == 2 && SfsMore(true, true, 2) == 3 && SfsMore(true, false, 2) == 1 && SfsMore(false, false, 0) == 0;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
