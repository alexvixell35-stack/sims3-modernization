namespace Ts3Fixes
{
    // Harness checks of WerewolfLogic.cs (docs/6100). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object WolfPackEndCheck(string what) { return WwlCheck("wolfpackend", what, kWpeWould); }
        public static object TopDogLoserCheck(string what) { return WwlCheck("topdogloser", what, kTdlWould); }
        public static object DyingBiteCheck(string what) { return WwlCheck("dyingbite", what, kDybWould); }
        public static object HunterStormTestCheck(string what) { return WwlCheck("hunterstormtest", what, kHstWould); }
        public static object GathererHuntCheck(string what) { return WwlCheck("gathererhunt", what, kGhtWould); }
        public static object ExWolfMotiveCheck(string what) { return WwlCheck("exwolfmotive", what, kEwmWould); }

        // would / fixed / errors are three slots in a row
        static object WwlCheck(string sw, string what, int would)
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
            bool rows = TdlWrong(true, false, true) && !TdlWrong(true, true, true) && !TdlWrong(false, false, true) && !TdlWrong(true, false, false)
                && GhtBand(0, 5, 3) == 2 && GhtBand(0, 1, 4) == 1 && GhtBand(3, 5, 4) == 3 && GhtBand(1, 0, 3) == 1 && GhtBand(1, -2, 3) == 1;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
