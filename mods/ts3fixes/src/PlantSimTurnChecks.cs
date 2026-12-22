namespace Ts3Fixes
{
    // Harness checks of PlantSimTurn.cs (docs/7102). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PlantWooHooNullCheck(string what) { return PtcCheck("plantwoohoonull", what, kPwnWould); }
        public static object PoisonKissTurnCheck(string what) { return PtcCheck("poisonkissturn", what, kPktWould); }
        public static object OccultCanBecomeCheck(string what) { return PtcCheck("occultcanbecome", what, kOcbWould); }
        public static object PlantHairColorCheck(string what) { return PtcCheck("planthaircolor", what, kPhcWould); }
        public static object PlantOutfitWaitCheck(string what) { return PtcCheck("plantoutfitwait", what, kPowWould); }
        public static object PlantSprinklerCheck(string what) { return PtcCheck("plantsprinkler", what, kPspWould); }

        // would / fixed / errors are three slots in a row
        static object PtcCheck(string sw, string what, int would)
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
            bool rows = OcbRefused(true, false, true, false) && OcbRefused(true, false, false, true) && !OcbRefused(false, false, true, true) && !OcbRefused(true, true, true, true) && !OcbRefused(true, false, false, false)
                && PowStuck(false, false, true, 1) && PowStuck(false, false, false, 60) && !PowStuck(false, false, false, 5) && !PowStuck(false, true, true, 90) && !PowStuck(true, false, true, 90);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
