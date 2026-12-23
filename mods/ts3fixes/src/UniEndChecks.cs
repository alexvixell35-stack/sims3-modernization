namespace Ts3Fixes
{
    // Harness checks of UniEnd.cs (docs/12307). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ExamcheatfreezeCheck(string what) { return UenCheck("examcheatfreeze", what, kUenFreeze); }
        public static object TermdonefeeCheck(string what) { return UenCheck("termdonefee", what, kUenFee); }
        public static object DropoutfailCheck(string what) { return UenCheck("dropoutfail", what, kUenVan); }

        // would / fixed / errors are three slots in a row
        static object UenCheck(string sw, string what, int would)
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
            bool rows = UenFreezes(true, true, true, 0) && !UenFreezes(true, true, true, 1) && !UenFreezes(true, true, false, 0) && !UenFreezes(true, false, true, 0) && !UenFreezes(false, true, true, 0)
                && UenFree(true, false, true) && !UenFree(true, true, true) && !UenFree(true, false, false) && !UenFree(false, false, true)
                && UenStep(false, 1, 0) == 1 && UenStep(false, 2, 5) == 2 && UenStep(false, 3, 9) == 3 && UenStep(true, 2, 5) == 0 && UenStep(true, 1, kUenLooks) == 3
                && UenStale(false, false) && UenStale(true, true) && !UenStale(true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
