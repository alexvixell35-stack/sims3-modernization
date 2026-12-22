namespace Ts3Fixes
{
    // Harness checks of RabbitErrands.cs (docs/11602). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CombouselistCheck(string what) { return RheCheck("combouselist", what, kRheUse); }
        public static object SellscienceguardCheck(string what) { return RheCheck("sellscienceguard", what, kRheSell); }
        public static object DivingworknoneCheck(string what) { return RheCheck("divingworknone", what, kRheDive); }
        public static object GhostrestorepayCheck(string what) { return RheCheck("ghostrestorepay", what, kRheGhost); }

        // would / fixed / errors are three slots in a row
        static object RheCheck(string sw, string what, int would)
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
            bool rows = RheLends(true, true, false) && !RheLends(false, true, false) && !RheLends(true, false, false) && !RheLends(true, true, true) && RheGone(false, true) && RheGone(true, false) && !RheGone(true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
