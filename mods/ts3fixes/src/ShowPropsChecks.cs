namespace Ts3Fixes
{
    // Harness checks of ShowProps.cs (docs/8600). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object RingfirecancelCheck(string what) { return ShpCheck("ringfirecancel", what, kShpRing); }
        public static object AgeswapyieldCheck(string what) { return ShpCheck("ageswapyield", what, kShpAge); }
        public static object StagekitlightsCheck(string what) { return ShpCheck("stagekitlights", what, kShpKit); }
        public static object BoxwoohoostuckCheck(string what) { return ShpCheck("boxwoohoostuck", what, kShpBox); }
        public static object HiredsingerkitCheck(string what) { return ShpCheck("hiredsingerkit", what, kShpHired); }

        // would / fixed / errors are three slots in a row
        static object ShpCheck(string sw, string what, int would)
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
            bool rows = ShpStep(5f, 10f, 0f) == 5f && ShpStep(5f, 10f, 8f) == 2f;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
