namespace Ts3Fixes
{
    // Harness checks of RummageAgain.cs (docs/12286). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object RecyclerummageresetCheck(string what) { return RmgCheck("recyclerummagereset", what, kRmgBin); }
        public static object FuturerummagecancelCheck(string what) { return RmgCheck("futurerummagecancel", what, kRmgPile); }
        public static object HomeworkhelpwaitCheck(string what) { return RmgCheck("homeworkhelp", what, kRmgHelp); }
        public static object PlaylistkeepCheck(string what) { return RmgCheck("playlistkeep", what, kRmgPlay); }
        public static object NanitejarleakCheck(string what) { return RmgCheck("nanitejarleak", what, kRmgJar); }

        // would / fixed / errors are three slots in a row
        static object RmgCheck(string sw, string what, int would)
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
            bool rows = RmgStale(true, false) && !RmgStale(true, true) && !RmgStale(false, false)
                && RmgNoFind(true, true, false) && !RmgNoFind(true, true, true) && !RmgNoFind(true, false, false) && !RmgNoFind(false, true, false)
                && RmgBusy(true, true) && !RmgBusy(true, false) && !RmgBusy(false, true)
                && RmgOnlyHim(true, true, 2) && !RmgOnlyHim(true, true, 1) && !RmgOnlyHim(true, false, 2) && !RmgOnlyHim(false, true, 2)
                && RmgSpent(true, false, false, false) && !RmgSpent(false, false, false, false) && !RmgSpent(true, true, false, false) && !RmgSpent(true, false, true, false) && !RmgSpent(true, false, false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
