namespace Ts3Fixes
{
    // Harness checks of AdventureSmallFixes.cs (docs/7604). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object RelicRadiusCheck(string what) { return WsmCheck("relicradius", what, kWsmRelic); }
        public static object KaraokeWatchCheck(string what) { return WsmCheck("karaokewatch", what, kWsmSong); }
        public static object SnakePanicEndCheck(string what) { return WsmCheck("snakepanicend", what, kWsmSnake); }
        public static object ForeignElderDeathCheck(string what) { return WsmCheck("foreignelderdeath", what, kWsmElder); }
        public static object BikeFadeGoneCheck(string what) { return WsmCheck("bikefadegone", what, kWsmBike); }
        public static object RubbleCountOnceCheck(string what) { return WsmCheck("rubblecountonce", what, kWsmRubble); }

        // would / fixed / errors are three slots in a row
        static object WsmCheck(string sw, string what, int would)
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
            bool rows = WsmElderAge(40f, 1f, 0f) == 41f && WsmElderAge(40f, 1f, 41f) == 41f && WsmElderAge(0f, 1f, 0f) == 0f;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
