namespace Ts3Fixes
{
    // Harness checks of MealsLeft.cs (docs/12258). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PlatecancelspoilCheck(string what) { return MlsCheck("platecancelspoil", what, kMlsPlate); }
        public static object PutawaynohomeCheck(string what) { return MlsCheck("putawaynohome", what, kMlsAway); }
        public static object StovepotclearCheck(string what) { return MlsCheck("stovepotclear", what, kMlsPot); }

        // would / fixed / errors are three slots in a row
        static object MlsCheck(string sw, string what, int would)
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
            bool rows = MlsUnfinished(true, true, false, false) && !MlsUnfinished(false, true, false, false) && !MlsUnfinished(true, false, false, false) && !MlsUnfinished(true, true, true, false) && !MlsUnfinished(true, true, false, true)
                && MlsNoPlace(true, false, false) && !MlsNoPlace(false, false, false) && !MlsNoPlace(true, true, false) && !MlsNoPlace(true, false, true)
                && MlsMayClear(true, false, false) && !MlsMayClear(false, false, false) && !MlsMayClear(true, true, false) && !MlsMayClear(true, false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
