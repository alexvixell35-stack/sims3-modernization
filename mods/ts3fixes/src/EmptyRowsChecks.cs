namespace Ts3Fixes
{
    // Harness checks of EmptyRows.cs (docs/12180). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object FuturetubCheck(string what) { return ErwCheck("futuretub", what, kErwTub); }
        public static object HoloforumCheck(string what) { return ErwCheck("holoforum", what, kErwHolo); }
        public static object TeddyautoCheck(string what) { return ErwCheck("teddyauto", what, kErwTeddy); }

        // would / fixed / errors are three slots in a row
        static object ErwCheck(string sw, string what, int would)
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
            bool rows = ErwNeeds(true, 0, false, true) && !ErwNeeds(true, 1, false, true) && !ErwNeeds(true, 0, false, false) && ErwNeeds(false, 5, false, true) && !ErwNeeds(false, 5, true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
