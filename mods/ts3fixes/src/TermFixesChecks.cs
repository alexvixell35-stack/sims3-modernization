namespace Ts3Fixes
{
    // Harness checks of TermFixes.cs (docs/8500). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object GradestuckCheck(string what) { return TrmCheck("gradestuck", what, kTrmGrade); }
        public static object TechgownCheck(string what) { return TrmCheck("techgown", what, kTrmTech); }
        public static object LatestgownCheck(string what) { return TrmCheck("latestgown", what, kTrmLatest); }
        public static object GradfinaleCheck(string what) { return TrmCheck("gradfinale", what, kTrmFinale); }
        public static object GradcleanupCheck(string what) { return TrmCheck("gradcleanup", what, kTrmClean); }
        public static object DegreeageCheck(string what) { return TrmCheck("degreeage", what, kTrmAge); }
        public static object ExamskippedCheck(string what) { return TrmCheck("examskipped", what, kTrmExam); }
        public static object ClasstoolateCheck(string what) { return TrmCheck("classtoolate", what, kTrmLate); }

        // would / fixed / errors are three slots in a row
        static object TrmCheck(string sw, string what, int would)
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
            bool rows = TrmRepair(float.NaN, 0, true) == 1 && TrmRepair(float.NaN, 0, false) == 0 && TrmRepair(float.NaN, 5, true) == 2 && TrmRepair(float.NaN, 5, false) == 2
                && TrmRepair(0f, 0, true) == 0 && TrmRepair(80f, 5, false) == 0 && TrmGown(2, false, false) == "amBodyEP9GraduationTechnology" && TrmGown(3, true, true) == "efBodyEP9GraduationScienceMed"
                && TrmTooLate(true, true, false) && TrmTooLate(true, false, true) && !TrmTooLate(true, true, true) && !TrmTooLate(false, true, false)
                && TrmGown(0, false, false) == null && TrmGown(7, false, false) == null;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
