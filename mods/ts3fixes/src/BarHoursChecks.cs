namespace Ts3Fixes
{
    // Harness checks of BarHours.cs (docs/12274). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object WerewolfhoursCheck(string what) { return BhrCheck("werewolfhours", what, kBhrWolf); }
        public static object BribekickedoutCheck(string what) { return BhrCheck("bribekickedout", what, kBhrBribe); }
        public static object JamstereohoursCheck(string what) { return BhrCheck("jamstereohours", what, kBhrJam); }

        static object BhrCheck(string sw, string what, int would)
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
            bool rows = BhrPaid(true, 2, 2) && BhrPaid(true, 3, 2) && !BhrPaid(true, 1, 2) && !BhrPaid(false, 3, 2) && !BhrPaid(true, 3, 0)
                && BhrAskedIn(0, 1) && BhrAskedIn(1, 2) && !BhrAskedIn(1, 1) && !BhrAskedIn(-1, 1) && !BhrAskedIn(1, 0)
                && BhrStaysOff(false, false) && !BhrStaysOff(true, false) && !BhrStaysOff(false, true) && !BhrStaysOff(true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
