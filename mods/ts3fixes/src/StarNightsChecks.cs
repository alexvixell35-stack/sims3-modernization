namespace Ts3Fixes
{
    // Harness checks of StarNights.cs (docs/10901). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ImpressnewCheck(string what) { return StrCheck("impressnew", what, kStrNew); }
        public static object PapstreetCheck(string what) { return StrCheck("papstreet", what, kStrStreet); }
        public static object BarsvisitedCheck(string what) { return StrCheck("barsvisited", what, kStrBars); }
        public static object ImpressonCheck(string what) { return StrCheck("impresson", what, kStrOn); }

        // would / fixed / errors are three slots in a row
        static object StrCheck(string sw, string what, int would)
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
            bool rows = StrGoesOn(true, false, false, 0) && !StrGoesOn(false, false, false, 0) && !StrGoesOn(true, true, false, 0) && !StrGoesOn(true, false, true, 0) && !StrGoesOn(true, false, false, 1) && StrBetter(true, 40f, 30f) && !StrBetter(false, 40f, 30f) && !StrBetter(true, 0f, 0f);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
