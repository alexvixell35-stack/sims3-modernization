namespace Ts3Fixes
{
    // Harness checks of KeptThings.cs (docs/11304). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object LittermomkeepCheck(string what) { return KepCheck("littermomkeep", what, kKepMom); }
        public static object ScavengerkeepCheck(string what) { return KepCheck("scavengerkeep", what, kKepFind); }
        public static object HolidayselectCheck(string what) { return KepCheck("holidayselect", what, kKepPlay); }
        public static object StallionrefreshCheck(string what) { return KepCheck("stallionrefresh", what, kKepStud); }
        public static object MayordisposeCheck(string what) { return KepCheck("mayordispose", what, kKepMayor); }

        // would / fixed / errors are three slots in a row
        static object KepCheck(string sw, string what, int would)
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
            bool rows = KepRows();
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
