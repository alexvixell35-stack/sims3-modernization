namespace Ts3Fixes
{
    // Harness checks of RelationPanel.cs (docs/10502). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object RelclearhiddenCheck(string what) { return RlpCheck("relclearhidden", what, kRlpHidden); }
        public static object RelfilterresetCheck(string what) { return RlpCheck("relfilterreset", what, kRlpFilter); }
        public static object RelportraitcamCheck(string what) { return RlpCheck("relportraitcam", what, kRlpCamera); }
        public static object FamilytitleskipCheck(string what) { return RlpCheck("familytitleskip", what, kRlpTitle); }

        // would / fixed / errors are three slots in a row
        static object RlpCheck(string sw, string what, int would)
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
            bool rows = RlpWrongFilter(33u, false) && !RlpWrongFilter(33u, true) && !RlpWrongFilter(255u, false) && !RlpWrongFilter(2u, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
