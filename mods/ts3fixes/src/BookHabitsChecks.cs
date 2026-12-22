namespace Ts3Fixes
{
    // Harness checks of BookHabits.cs (docs/10103). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BooksputawayCheck(string what) { return BkhCheck("booksputaway", what, kBkhAway); }
        public static object BookreturnCheck(string what) { return BkhCheck("bookreturn", what, kBkhBack); }
        public static object ReadstartedCheck(string what) { return BkhCheck("readstarted", what, kBkhGoOn); }
        public static object ReadwrittenCheck(string what) { return BkhCheck("readwritten", what, kBkhNovel); }

        // would / fixed / errors are three slots in a row
        static object BkhCheck(string sw, string what, int would)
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
            bool rows = BkhLeaves(false, false, true, true) && !BkhLeaves(false, false, false, true) && BkhLeaves(false, false, false, false) && !BkhLeaves(true, false, true, false) && !BkhLeaves(false, true, true, false)
                && BkhGoesBack(true, false, true, false, true, true, false, false, false) && !BkhGoesBack(true, true, true, false, true, true, false, false, false) && !BkhGoesBack(true, false, false, true, true, true, false, false, false)
                && !BkhGoesBack(true, false, true, false, true, true, true, false, false) && !BkhGoesBack(true, false, true, false, true, true, false, true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
