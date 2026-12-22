namespace Ts3Fixes
{
    // Harness checks of WakeAndBed.cs (docs/9900). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SelfemployedbedtimeCheck(string what) { return WabCheck("selfemployedbedtime", what, kWabBed); }
        public static object AlarmmodernwakeCheck(string what) { return WabCheck("alarmmodernwake", what, kWabAlarm); }
        public static object MakebedafterCheck(string what) { return WabCheck("makebedafter", what, kWabMake); }

        // would / fixed / errors are three slots in a row
        static object WabCheck(string sw, string what, int would)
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
            bool rows = WabNoHour(float.MaxValue) && !WabNoHour(7.5f) && WabNightVenue(true, true, 16f, 3f) && !WabNightVenue(false, true, 16f, 3f) && !WabNightVenue(true, true, 8f, 24f) && !WabNightVenue(true, false, 0f, 0f) && WabGoesFirst(false, false) && !WabGoesFirst(true, false) && !WabGoesFirst(false, true) && WabNightSim(true, false) && !WabNightSim(true, true) && !WabNightSim(false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
