namespace Ts3Fixes
{
    // Harness checks of AlienPowers.cs (docs/7301). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ShockwaveLotCheck(string what) { return AlpCheck("shockwavelot", what, kAlpWave); }
        public static object MeltdownRearmCheck(string what) { return AlpCheck("meltdownrearm", what, kAlpMelt); }
        public static object RockCreditActiveCheck(string what) { return AlpCheck("rockcreditactive", what, kAlpRock); }
        public static object AlienVisitHourCheck(string what) { return AlpCheck("alienvisithour", what, kAlpHour); }

        // would / fixed / errors are three slots in a row
        static object AlpCheck(string sw, string what, int would)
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
            bool rows = AlpNextVisit(2f, 3) == 25f && AlpNextVisit(0f, 0) == 24f && AlpCounts(true, true) && !AlpCounts(true, false) && !AlpCounts(false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
