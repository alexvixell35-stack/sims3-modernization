namespace Ts3Fixes
{
    // Harness checks of JobBase.cs (docs/9200). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object JobtagoffhoursCheck(string what) { return JbsCheck("jobtagoffhours", what, kJbsOff); }
        public static object JobshiftendCheck(string what) { return JbsCheck("jobshiftend", what, kJbsEnd); }
        public static object JobreselectCheck(string what) { return JbsCheck("jobreselect", what, kJbsBack); }
        public static object JobonthewayCheck(string what) { return JbsCheck("jobontheway", what, kJbsWay); }
        public static object JobendnoteCheck(string what) { return JbsCheck("jobendnote", what, kJbsNote); }
        public static object JobtaskpayCheck(string what) { return JbsCheck("jobtaskpay", what, kJbsTask); }
        public static object JobcooldownCheck(string what) { return JbsCheck("jobcooldown", what, kJbsCool); }
        public static object JobstarsCheck(string what) { return JbsCheck("jobstars", what, kJbsStars); }
        public static object JobxpzeroCheck(string what) { return JbsCheck("jobxpzero", what, kJbsZero); }
        public static object JobpensionCheck(string what) { return JbsCheck("jobpension", what, kJbsPension); }
        public static object JobnoticeallCheck(string what) { return JbsCheck("jobnoticeall", what, kJbsMore); }
        public static object JobmusicCheck(string what) { return JbsCheck("jobmusic", what, kJbsMusic); }
        public static object JobbuttonCheck(string what) { return JbsCheck("jobbutton", what, kJbsButton); }

        // would / fixed / errors are three slots in a row
        static object JbsCheck(string sw, string what, int would)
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
            bool rows = JbsStay(true, false) && JbsStay(false, true) && !JbsStay(false, false) && JbsDays(100L, 160L, 40L) == 100L && JbsStarXp(40f, 199) == 0f && JbsStarXp(200f, 199) == 200f;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
