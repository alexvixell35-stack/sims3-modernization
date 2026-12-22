namespace Ts3Fixes
{
    // Harness checks of TripQuest.cs (docs/10704). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BoardnextCheck(string what) { return TqsCheck("boardnext", what, kTqsBoard); }
        public static object TreasuresweepCheck(string what) { return TqsCheck("treasuresweep", what, kTqsSweep); }

        // would / fixed / errors are three slots in a row
        static object TqsCheck(string sw, string what, int would)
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
            bool rows = TqsMore(true, false, 1, 5) && !TqsMore(false, false, 1, 5) && !TqsMore(true, true, 1, 5) && !TqsMore(true, false, 5, 5) && TqsGoesOn(true, false, true, false, 0) && !TqsGoesOn(false, false, true, false, 0)
                && !TqsGoesOn(true, true, true, false, 0) && !TqsGoesOn(true, false, false, false, 0) && !TqsGoesOn(true, false, true, true, 0) && !TqsGoesOn(true, false, true, false, 1);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
