namespace Ts3Fixes
{
    // Harness checks of VampDay.cs (docs/10801). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object VampbedtimeCheck(string what) { return VdyCheck("vampbedtime", what, kVdyBed); }
        public static object VampbedtimehhCheck(string what) { return VdyCheck("vampbedtimehh", what, kVdyBedHh); }
        public static object VampgoinsidehhCheck(string what) { return VdyCheck("vampgoinsidehh", what, kVdySun); }
        public static object VampthirststopCheck(string what) { return VdyCheck("vampthirststop", what, kVdyThirst); }

        // would / fixed / errors are three slots in a row
        static object VdyCheck(string sw, string what, int would)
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
            bool rows = VdyNight(true, false, false) && !VdyNight(false, false, false) && !VdyNight(true, true, false) && !VdyNight(true, false, true) && VdyFree(true, false) && !VdyFree(false, false) && !VdyFree(true, true) && UrnRows();
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
