namespace Ts3Fixes
{
    // Harness checks of ShowRest.cs (docs/8606). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PooloddsCheck(string what) { return ShrCheck("poolodds", what, kShrOdds); }
        public static object PooljoinCheck(string what) { return ShrCheck("pooljoin", what, kShrJoin); }
        public static object TrampolinelevelCheck(string what) { return ShrCheck("trampolinelevel", what, kShrJump); }
        public static object PensiontravelCheck(string what) { return ShrCheck("pensiontravel", what, kShrPension); }

        // would / fixed / errors are three slots in a row
        static object ShrCheck(string sw, string what, int would)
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
            bool rows = ShrFirstWins(0f, 0f, 0.4f) && !ShrFirstWins(0f, 0f, 0.6f) && ShrFirstWins(300f, 100f, 0.7f) && !ShrFirstWins(300f, 100f, 0.8f) && !ShrFirstWins(0f, 100f, 0.1f)
                && ShrEnds(true, true, true) && !ShrEnds(true, false, true) && ShrEnds(true, false, false) && !ShrEnds(false, true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
