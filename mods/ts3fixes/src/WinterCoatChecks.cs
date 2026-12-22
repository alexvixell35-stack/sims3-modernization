namespace Ts3Fixes
{
    // Harness checks of WinterCoat.cs (docs/11200). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CoatinsideCheck(string what) { return WcoCheck("coatinside", what, kWcoInside); }
        public static object CoatbackCheck(string what) { return WcoCheck("coatback", what, kWcoBack); }
        public static object CostumecoatCheck(string what) { return WcoCheck("costumecoat", what, kWcoCostume); }
        public static object ToddlercoatCheck(string what) { return WcoCheck("toddlercoat", what, kWcoToddler); }
        public static object TouristcoatCheck(string what) { return WcoCheck("touristcoat", what, kWcoTourist); }

        // would / fixed / errors are three slots in a row
        static object WcoCheck(string sw, string what, int would)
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
            bool rows = WcoPlayers(true, false, 5, 0) && WcoPlayers(true, true, 9, 5) && !WcoPlayers(true, true, 5, 9) && !WcoPlayers(false, false, 0, 0)
                && WcoIndex(2, 3) == 2 && WcoIndex(-1, 1) == 0 && WcoIndex(-1, 2) == -1 && WcoIndex(5, 2) == -1 && WcoIndex(-1, 0) == -1;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
