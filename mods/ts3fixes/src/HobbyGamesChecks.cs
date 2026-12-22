namespace Ts3Fixes
{
    // Harness checks of HobbyGames.cs (docs/8205). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ChessrankstaleCheck(string what) { return HgmCheck("chessrankstale", what, kHgmChess); }
        public static object BowlingturnCheck(string what) { return HgmCheck("bowlingturn", what, kHgmBowl); }
        public static object TattoolateCheck(string what) { return HgmCheck("tattoolate", what, kHgmTattoo); }
        public static object MuralstartoverCheck(string what) { return HgmCheck("muralstartover", what, kHgmMural); }

        // would / fixed / errors are three slots in a row
        static object HgmCheck(string sw, string what, int would)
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
            bool rows = HgmSamePair("a", "b", "b", "a") && !HgmSamePair("a", "b", "a", "c") && !HgmSamePair(null, null, null, null)
                && HgmNext(new bool[] { true, false }, 0) == 1 && HgmNext(new bool[] { true, true }, 0) == -1 && HgmNext(new bool[] { false, true, true }, 1) == 0
                && HgmClean(true, 4f, 7f, 0.5f) && !HgmClean(true, 3f, 7f, 0.5f) && !HgmClean(false, 4f, 7f, 0.5f) && !HgmClean(true, 7f, 7f, 0.5f);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
