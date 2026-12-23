namespace Ts3Fixes
{
    // Harness checks of Clinics.cs (docs/9201). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ClinicclosingCheck(string what) { return ClnCheck("clinicclosing", what, kClnClose); }
        public static object ClinicagainCheck(string what) { return ClnCheck("clinicagain", what, kClnAgain); }
        public static object ClinicendCheck(string what) { return ClnCheck("clinicend", what, kClnEnd); }
        public static object ClinicquitCheck(string what) { return ClnCheck("clinicquit", what, kClnQuit); }
        public static object HousecallstaleCheck(string what) { return ClnCheck("housecallstale", what, kClnStale); }
        public static object HousecallpatientCheck(string what) { return ClnCheck("housecallpatient", what, kClnPatient); }
        public static object HousecallholdCheck(string what) { return ClnCheck("housecallhold", what, kClnHold); }
        public static object LecturecountCheck(string what) { return ClnCheck("lecturecount", what, kClnLecture); }
        public static object LecturehourCheck(string what) { return ClnCheck("lecturehour", what, kClnHour); }
        public static object AutographloadCheck1766(string what) { return ClnCheck("autographload", what, kClnFans); }
        public static object AutographclosingCheck(string what) { return ClnCheck("autographclosing", what, kClnFanEnd); }

        // would / fixed / errors are three slots in a row
        static object ClnCheck(string sw, string what, int would)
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
            bool rows = ClnRank(false, true, true, false) == 3 && ClnRank(false, true, false, false) == 2 && ClnRank(false, false, true, false) == 1 && ClnRank(false, true, true, true) == 0 && ClnRank(true, true, true, false) == -1 && ClnToneStart(5, 3) == -2;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
