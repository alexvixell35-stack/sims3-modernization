namespace Ts3Fixes
{
    // Harness checks of WeddingRules.cs (docs/9500). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object RingsretryCheck(string what) { return WdfCheck("ringsretry", what, kWdfRings); }
        public static object WeddinggatherCheck(string what) { return WdfCheck("weddinggather", what, kWdfGather); }
        public static object MarryrefusedCheck(string what) { return WdfCheck("marryrefused", what, kWdfRefused); }
        public static object CeremonyloadCheck(string what) { return WdfCheck("ceremonyload", what, kWdfLoad); }
        public static object WeddingguestpartnerCheck(string what) { return WdfCheck("weddingguestpartner", what, kWdfPartner); }
        public static object WeddingcakepickCheck(string what) { return WdfCheck("weddingcakepick", what, kWdfCake); }

        // would / fixed / errors are three slots in a row
        static object WdfCheck(string sw, string what, int would)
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
            bool rows = WdfAgain(false, false, false, false, true) && !WdfAgain(true, false, false, false, true) && !WdfAgain(false, true, false, false, true) && !WdfAgain(false, false, true, false, true)
                && !WdfAgain(false, false, false, true, true) && !WdfAgain(false, false, false, false, false) && WdfExpected(true, false, true, true, 9f, 5f) && WdfExpected(true, false, true, false, 1f, 5f)
                && !WdfExpected(true, false, true, true, 4f, 5f) && !WdfExpected(true, false, false, true, 9f, 5f) && !WdfExpected(true, true, true, true, 9f, 5f) && !WdfExpected(false, false, true, true, 9f, 5f)
                && WdfCakeRank(false, false) == 2 && WdfCakeRank(false, true) == 1 && WdfCakeRank(true, false) == 0;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
