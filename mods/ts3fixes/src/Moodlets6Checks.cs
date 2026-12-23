namespace Ts3Fixes
{
    // Harness checks of Moodlets6.cs (docs/12255). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BetrayaltripCheck(string what) { return M6dCheck("betrayaltrip", what, kM6dBetray); }
        public static object HeartbrokentripCheck(string what) { return M6dCheck("heartbrokentrip", what, kM6dHeart); }
        public static object RoyalthumbCheck(string what) { return M6dCheck("royalthumb", what, kM6dRoyal); }
        public static object CaravanpartnerCheck(string what) { return M6dCheck("caravanpartner", what, kM6dCaravan); }

        // would / fixed / errors are three slots in a row
        static object M6dCheck(string sw, string what, int would)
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
            bool rows = !M6dKeepsClothes(false, false, false, false) && M6dKeepsClothes(true, false, false, false) && M6dKeepsClothes(false, true, false, false)
                && M6dKeepsClothes(false, false, true, false) && M6dKeepsClothes(false, false, false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
