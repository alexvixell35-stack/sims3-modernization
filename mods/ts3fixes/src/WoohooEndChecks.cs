namespace Ts3Fixes
{
    // Harness checks of WoohooEnd.cs (docs/12299). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CaravancancelCheck(string what) { return WecCheck("caravancancel", what, kWecCaravan); }
        public static object CavecancelCheck(string what) { return WecCheck("cavecancel", what, kWecCave); }
        public static object CavebusyCheck(string what) { return WecCheck("cavebusy", what, kWecBusy); }
        public static object TrailerstingCheck(string what) { return WecCheck("trailersting", what, kWecSting); }
        public static object CaravanfxresetCheck(string what) { return WecCheck("caravanfxreset", what, kWecFx); }

        // would / fixed / errors are three slots in a row
        static object WecCheck(string sw, string what, int would)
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
            bool rows = WecAskerStep(false, true, true, false) == 0 && WecAskerStep(true, false, true, true) == 0 && WecAskerStep(true, true, true, true) == 1 && WecAskerStep(true, true, true, false) == 2
                && WecCaveMine(true, true, 1, true) && !WecCaveMine(true, true, 2, true) && !WecCaveMine(true, true, 1, false) && !WecCaveMine(false, true, 1, true) && !WecCaveMine(true, false, 1, true)
                && WecStings(true, false, true, true) && !WecStings(false, false, true, true) && !WecStings(true, true, true, true) && !WecStings(true, false, false, true) && !WecStings(true, false, true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
