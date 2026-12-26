namespace Ts3Fixes
{
    // Harness checks of MoonOptions.cs (docs/6701). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object OptionsWeatherKeepCheck(string what) { return MoCheck("optionsweatherkeep", what, kMoWeather); }
        public static object MoonLockApplyCheck(string what) { return MoCheck("moonlockapply", what, kMoLock); }
        public static object MoonTooltipCheck(string what) { return MoCheck("moontooltip", what, kMoTip); }

        // would / fixed / errors are three slots in a row
        static object MoCheck(string sw, string what, int would)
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
            bool rows = MoSetPhase(true, false) && !MoSetPhase(true, true) && !MoSetPhase(false, true) && !MoSetPhase(false, false)
                && MoChanged(new object[] { true, 7u }, new object[] { true, 8u }) && !MoChanged(new object[] { true, 7u }, new object[] { true, 7u });
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
