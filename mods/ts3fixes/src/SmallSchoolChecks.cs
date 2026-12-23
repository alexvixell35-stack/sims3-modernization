namespace Ts3Fixes
{
    // Harness checks of SmallSchool.cs (docs/12192). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object FinalsdaysundayCheck(string what) { return SmsCheck("finalsdaysunday", what, kSmsFinals); }
        public static object FieldtripemptyCheck(string what) { return SmsCheck("fieldtripempty", what, kSmsTrip); }
        public static object PhonewitnessCheck(string what) { return SmsCheck("phonewitness", what, kSmsPhone); }

        // would / fixed / errors are three slots in a row
        static object SmsCheck(string sw, string what, int would)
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
            bool rows = SmsDays(12, true, 7) == 5 && SmsDays(6, false, 6) == 6 && SmsDays(4, false, 8) == 4 && SmsDays(5, true, 7) == 5 && SmsDays(5, true, 14) == 5 && SmsHears(true, true, true, true, false) && !SmsHears(false, true, true, true, false) && !SmsHears(true, false, true, true, false) && !SmsHears(true, true, false, true, false) && !SmsHears(true, true, true, false, false) && !SmsHears(true, true, true, true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
