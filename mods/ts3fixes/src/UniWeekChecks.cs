namespace Ts3Fixes
{
    // Harness checks of UniWeek.cs (docs/10601). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object FirstclassnoticeCheck(string what) { return UwkCheck("firstclassnotice", what, kUwkFirst); }
        public static object GroupstudyseatsCheck(string what) { return UwkCheck("groupstudyseats", what, kUwkSeats); }
        public static object StudytonekeepCheck(string what) { return UwkCheck("studytonekeep", what, kUwkStudy); }
        public static object WorkouttonekeepCheck(string what) { return UwkCheck("workouttonekeep", what, kUwkGym); }
        public static object ReportcardonceCheck(string what) { return UwkCheck("reportcardonce", what, kUwkCard); }
        public static object TraitkeepneedsCheck(string what) { return UwkCheck("traitkeepneeds", what, kUwkTraits); }
        public static object GradefreezekeepCheck(string what) { return UwkCheck("gradefreezekeep", what, kUwkFreeze); }
        public static object BookgnomeCheck(string what) { return UwkCheck("bookgnome", what, kUwkGnome); }
        public static object GradestudyCheck(string what) { return UwkCheck("gradestudy", what, kUwkSelf); }
        public static object PregclasskeepCheck(string what) { return UwkCheck("pregclasskeep", what, kUwkBaby); }

        // would / fixed / errors are three slots in a row
        static object UwkCheck(string sw, string what, int would)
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
            bool rows = UwkNext(new float[] { 8f, 16f }, new bool[] { false, true }, 6f) == 16f && UwkNext(new float[] { 8f }, new bool[] { true }, 9f) == -1f
                && UwkTime(-1f, 5f, 2f, 1.5f) && !UwkTime(3f, 5f, 2f, 1.5f) && !UwkTime(-1f, 1f, 2f, 1.5f);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
