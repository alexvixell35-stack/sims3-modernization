namespace Ts3Fixes
{
    // Harness checks of ReportsPlaypen.cs (docs/12278). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object OverclockcancelCheck(string what) { return RpwCheck("overclockcancel", what, kRpwClock); }
        public static object ReportonceCheck(string what) { return RpwCheck("reportonce", what, kRpwOnce); }
        public static object ReportcountCheck(string what) { return RpwCheck("reportcount", what, kRpwCount); }
        public static object TalkcastghostCheck(string what) { return RpwCheck("talkcastghost", what, kRpwCast); }
        public static object PenplayownCheck(string what) { return RpwCheck("penplayown", what, kRpwPlay); }
        public static object LaptopmouseCheck(string what) { return RpwCheck("laptopmouse", what, kRpwMouse); }

        // would / fixed / errors are three slots in a row
        static object RpwCheck(string sw, string what, int would)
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
            bool rows = RpwRoll(false, 0f, 0.25f, 0.25f) == 0 && RpwRoll(false, 0.9f, 0.25f, 0.25f) == 0 && RpwRoll(true, 0.1f, 0.25f, 0.25f) == 1
                && RpwRoll(true, 0.3f, 0.25f, 0.25f) == 2 && RpwRoll(true, 0.6f, 0.25f, 0.25f) == 3
                && RpwDone(true, false, true) && !RpwDone(true, true, false) && RpwDone(false, true, false) && !RpwDone(false, false, true)
                && RpwGhost(false, true) && RpwGhost(true, false) && RpwGhost(false, false) && !RpwGhost(true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
