namespace Ts3Fixes
{
    // Harness checks of CampTrip.cs (docs/10700). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CampfridgeCheck(string what) { return CtrCheck("campfridge", what, kCtrFridge); }
        public static object CamprepairCheck(string what) { return CtrCheck("camprepair", what, kCtrRepair); }
        public static object PackcampCheck(string what) { return CtrCheck("packcamp", what, kCtrPack); }

        // would / fixed / errors are three slots in a row
        static object CtrCheck(string sw, string what, int would)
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
            bool rows = CtrCamp(true, true) && !CtrCamp(true, false) && !CtrCamp(false, true) && CtrPacks(true, true, false) && !CtrPacks(false, true, false) && !CtrPacks(true, false, false) && !CtrPacks(true, true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
