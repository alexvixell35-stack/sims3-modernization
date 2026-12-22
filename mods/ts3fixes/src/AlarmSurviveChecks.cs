namespace Ts3Fixes
{
    // Harness checks of AlarmSurvive.cs (docs/12300). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object AlarmsurviveCheck(string what) { return AlsCheck("alarmsurvive", what, kAlsKeep); }
        public static object AgingstepsCheck(string what) { return AlsCheck("agingsteps", what, kAlsStep); }

        // would / fixed / errors are three slots in a row
        static object AlsCheck(string sw, string what, int would)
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
            bool rows = AlsInARow(10, 34, 24, 1) && !AlsInARow(10, 58, 24, 1) && AlsInARow(10, 13, 1, 5) && !AlsInARow(34, 10, 24, 1) && !AlsDrop(1) && !AlsDrop(2) && AlsDrop(3);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
