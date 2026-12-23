namespace Ts3Fixes
{
    // Harness checks of TalkMemory.cs (docs/10002). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object TraitlearnedCheck(string what) { return TkmCheck("traitlearned", what, kTkmTrait); }
        public static object OrderedmoodendsCheck(string what) { return TkmCheck("orderedmoodends", what, kTkmMood); }
        public static object WornjokesCheck(string what) { return TkmCheck("wornjokes", what, kTkmWorn); }
        public static object FriendiconCheck(string what) { return TkmCheck("friendicon", what, kTkmIcon); }
        public static object DaylectureCheck(string what) { return TkmCheck("daylecture", what, kTkmLecture); }
        public static object BadtalkreactCheck(string what) { return TkmCheck("badtalkreact", what, kTkmReact); }
        public static object ChildleavestalkCheck(string what) { return TkmCheck("childleavestalk", what, kTkmChild); }

        // would / fixed / errors are three slots in a row
        static object TkmCheck(string sw, string what, int would)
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
            bool rows = TkmWorth(0.6f, 0.1f) == 0.1f && TkmWorth(0.01f, 0.1f) == 0.01f && TkmShows(true, true, true, true) && !TkmShows(false, true, true, true) && !TkmShows(true, true, false, true) && !TkmShows(true, true, true, false)
                && TkmFirst(true, true, false) && TkmFirst(true, false, true) && !TkmFirst(true, false, false) && !TkmFirst(false, true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
