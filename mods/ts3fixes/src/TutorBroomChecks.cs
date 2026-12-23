namespace Ts3Fixes
{
    // Harness checks of TutorBroom.cs (docs/12254). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object TutorwaitCheck(string what) { return TubrCheck("tutorwait", what, kTubrTutor); }
        public static object BroomtipgoneCheck(string what) { return TubrCheck("broomtipgone", what, kTubrTip); }

        // would / fixed / errors are three slots in a row
        static object TubrCheck(string sw, string what, int would)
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
            bool rows = TubrRan(1) && !TubrRan(0) && TubrLost(true, false, false) && !TubrLost(true, true, false) && !TubrLost(true, false, true) && !TubrLost(false, false, false)
                && TubrTellTutor(true, true) && TubrTellTutor(false, false) && !TubrTellTutor(false, true)
                && TubrNoTip(true, false) && !TubrNoTip(true, true) && !TubrNoTip(false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
