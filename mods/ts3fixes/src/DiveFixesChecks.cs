namespace Ts3Fixes
{
    // Harness checks of DiveFixes.cs (docs/8301). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SurfacefallbackCheck(string what) { return DvfCheck("surfacefallback", what, kDvfUp); }
        public static object CavetunnelblockedCheck(string what) { return DvfCheck("cavetunnelblocked", what, kDvfCave); }
        public static object KrakencooldownlateCheck(string what) { return DvfCheck("krakencooldownlate", what, kDvfKraken); }
        public static object SharkcallbackleakCheck(string what) { return DvfCheck("sharkcallbackleak", what, kDvfShark); }

        // would / fixed / errors are three slots in a row
        static object DvfCheck(string sw, string what, int would)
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
            bool rows = DvfSurface(true) == 1 && DvfSurface(false) == 0 && DvfNoSpot(true, 1, 1, false, false) == 1 && DvfNoSpot(true, 0, 1, false, true) == 0
                && DvfNoSpot(false, 0, 1, true, true) == 2 && DvfNoSpot(false, 0, 1, true, false) == 0 && DvfNoSpot(false, 0, 0, false, true) == 0
                && DvfForget(false, true) && !DvfForget(true, true) && !DvfForget(false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
