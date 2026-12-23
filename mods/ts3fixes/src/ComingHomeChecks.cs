namespace Ts3Fixes
{
    // Harness checks of ComingHome.cs (docs/12194). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BroadcastcatchupCheck(string what) { return ChmCheck("broadcastcatchup", what, kChmBcast); }
        public static object SitterhalfhourCheck(string what) { return ChmCheck("sitterhalfhour", what, kChmHalf); }
        public static object SitternochildCheck(string what) { return ChmCheck("sitternochild", what, kChmEmpty); }
        public static object FridgekeepplayedCheck(string what) { return ChmCheck("fridgekeepplayed", what, kChmFridge); }

        // would / fixed / errors are three slots in a row
        static object ChmCheck(string sw, string what, int would)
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
            bool rows = ChmKeep(0.4f, 5, 1) == 0.4f && System.Math.Abs(ChmKeep(479.5f, 0, 10) - 0.5f) < 0.01f && System.Math.Abs(ChmKeep(479.5f, 11, 10) - 2.5f) < 0.01f && ChmKeep(1.5f, 50, 1) == 1.5f && ChmStay(-1f, 100f, 0.5f) && ChmStay(100f, 129f, 0.5f) && !ChmStay(100f, 130f, 0.5f) && !ChmStay(-1f, 100f, 0f) && ChmNobody(0, 2, 2) && !ChmNobody(0, 2, 1) && !ChmNobody(1, 1, 1) && !ChmNobody(0, 0, 0);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
