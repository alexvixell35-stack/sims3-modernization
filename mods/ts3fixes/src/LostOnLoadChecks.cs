namespace Ts3Fixes
{
    // Harness checks of LostOnLoad.cs (docs/12229). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object StorebuffloadCheck(string what) { return LolCheck("storebuffload", what, kLolBuff); }
        public static object ResortweddingloadCheck(string what) { return LolCheck("resortweddingload", what, kLolWed); }
        public static object SpawnerwaitloadCheck(string what) { return LolCheck("spawnerwaitload", what, kLolSpawn); }

        // would / fixed / errors are three slots in a row
        static object LolCheck(string sw, string what, int would)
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
            bool rows = LolHour(77, 12, 9, 20) == LolHour(77, 12, 9, 20) && LolHour(77, 12, 9, 9) == 9 && LolHoursOk() && LolAhead(8f, 7f, 9) && !LolAhead(9f, 7f, 9) && !LolAhead(6f, 7f, 9) && !LolAhead(21f, 7f, 20) && LolKeeps(3f, 20f) && !LolKeeps(0f, 20f) && !LolKeeps(20f, 20f);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
