namespace Ts3Fixes
{
    // Harness checks of SchoolDays.cs (docs/9702). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SchoolmovekeepCheck(string what) { return SdyCheck("schoolmovekeep", what, kSdyMove); }
        public static object HomeworkbedCheck(string what) { return SdyCheck("homeworkbed", what, kSdyBed); }
        public static object HomeworkwithcountCheck(string what) { return SdyCheck("homeworkwithcount", what, kSdyWith); }
        public static object SchoolstaylateCheck(string what) { return SdyCheck("schoolstaylate", what, kSdyLate); }
        public static object SchoolclubdoneCheck(string what) { return SdyCheck("schoolclubdone", what, kSdyDone); }
        public static object SchoolresetdayCheck(string what) { return SdyCheck("schoolresetday", what, kSdyReset); }
        public static object DetentionhomeCheck(string what) { return SdyCheck("detentionhome", what, kSdyHome); }

        // would / fixed / errors are three slots in a row
        static object SdyCheck(string sw, string what, int would)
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
            bool rows = SdyEvening(3.6) == SdyEvening(4.3) && SdyEvening(4.4) != SdyEvening(4.6) && SdyDetained(2f, 2f) && !SdyDetained(0.2f, 2f) && !SdyDetained(20f, 2f);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
