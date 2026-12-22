namespace Ts3Fixes
{
    // Harness checks of LectureFixes.cs (docs/8501). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object LecturequeueCheck(string what) { return LecCheck("lecturequeue", what, kLecQueue); }
        public static object ProfessorwaitCheck(string what) { return LecCheck("professorwait", what, kLecWait); }
        public static object LectureloadCheck(string what) { return LecCheck("lectureload", what, kLecLoad); }
        public static object StaleclassmateCheck(string what) { return LecCheck("staleclassmate", what, kLecStale); }
        public static object LectureretryCheck(string what) { return LecCheck("lectureretry", what, kLecRetry); }
        public static object LecturenoboardCheck(string what) { return LecCheck("lecturenoboard", what, kLecBoard); }
        public static object LecturechairsCheck(string what) { return LecCheck("lecturechairs", what, kLecChairs); }
        public static object LecturestartCheck(string what) { return LecCheck("lecturestart", what, kLecStart); }

        // would / fixed / errors are three slots in a row
        static object LecCheck(string sw, string what, int would)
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
            bool rows = LecOrder(false, 5ul, new System.Collections.Generic.List<ulong>()) && !LecOrder(true, 5ul, new System.Collections.Generic.List<ulong>()) && !LecOrder(false, 5ul, new System.Collections.Generic.List<ulong>(new ulong[] { 5ul }))
                && System.Math.Abs(LecDelay(4.5f, 3f, 1f) - 0.5f) < 0.001f && LecDelay(3.9f, 3f, 1f) == 0f && LecDelay(2f, 3f, 1f) == 0f
                && LecPodiumOnly(0, true, false) && !LecPodiumOnly(1, true, false) && !LecPodiumOnly(0, false, false) && !LecPodiumOnly(0, true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
