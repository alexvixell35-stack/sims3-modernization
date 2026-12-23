namespace Ts3Fixes
{
    // Harness checks of BabyNights.cs (docs/9600). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BabyneedfirstCheck(string what) { return BbnCheck("babyneedfirst", what, kBbnNeed); }
        public static object BabyoneclaimCheck(string what) { return BbnCheck("babyoneclaim", what, kBbnClaim); }
        public static object BabywalkoneCheck(string what) { return BbnCheck("babywalkone", what, kBbnWalk); }
        public static object BacktobedCheck(string what) { return BbnCheck("backtobed", what, kBbnBed); }

        // would / fixed / errors are three slots in a row
        static object BbnCheck(string sw, string what, int would)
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
            bool rows = BbnTop(0f, 0f, 0f) == 0 && BbnTop(0.2f, 0.5f, 0.1f) == 2 && BbnTop(0.5f, 0.5f, 0f) == 1 && BbnTop(0f, 0f, 0.1f) == 3 && BbnNext(true, false, false, false, false, true) == 2 && BbnNext(true, false, false, true, false, true) == 0 && BbnNext(true, false, false, false, true, true) == 0 && BbnNext(true, false, true, false, false, true) == 1 && BbnNext(false, false, false, false, false, true) == 1 && BbnGood(false, 30f, 30f) && !BbnGood(false, 31f, 30f) && BbnGood(true, 300f, 30f);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
