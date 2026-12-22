namespace Ts3Fixes
{
    // Harness checks of ChoreFollow.cs (docs/9602). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CleanroundCheck(string what) { return ChfCheck("cleanround", what, kChfRound); }
        public static object LaundryfollowCheck(string what) { return ChfCheck("laundryfollow", what, kChfWash); }
        public static object LeftoversawayCheck(string what) { return ChfCheck("leftoversaway", what, kChfFood); }
        public static object EmptypottyCheck(string what) { return ChfCheck("emptypotty", what, kChfPotty); }
        public static object EmptybinCheck(string what) { return ChfCheck("emptybin", what, kChfBin); }

        // would / fixed / errors are three slots in a row
        static object ChfCheck(string sw, string what, int would)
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
            bool rows = ChfSame(true, false, 5, 5) && !ChfSame(true, false, 6, 5) && !ChfSame(false, false, 5, 5) && !ChfSame(true, true, 5, 5) && ChfFree(true, true, false, false, false) && !ChfFree(true, true, true, false, false) && !ChfFree(true, false, false, false, false) && !ChfFree(false, true, false, false, false) && !ChfFree(true, true, false, true, false) && !ChfFree(true, true, false, false, true) && UrnRows();
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
