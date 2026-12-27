namespace Ts3Fixes
{
    // Harness checks of TruckFixes.cs (docs/7700). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object FoodTruckDriveCheck(string what) { return TrkCheck("foodtruckdrive", what, 66000); }
        public static object FoodTruckBusyCheck(string what) { return TrkCheck("foodtruckbusy", what, 66003); }
        public static object FoodTruckPlateCheck(string what) { return TrkCheck("foodtruckplate", what, 66006); }

        // would / fixed / errors are three slots in a row
        static object TrkCheck(string sw, string what, int would)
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
            bool rows = !TrkStuck(true, 0f, 0.5f) && !TrkStuck(true, 0.4f, 0.5f) && TrkStuck(true, 0.5f, 0.5f) && TrkStuck(false, 0f, 0.5f) && TrkWait(true, false, 1) && !TrkWait(true, false, 0) && !TrkWait(false, false, 1) && !TrkWait(true, true, 1);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
