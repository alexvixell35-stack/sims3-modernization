using Sims3.Gameplay.Interactions;

namespace Ts3Fixes
{
    // Harness checks of WorkSleep.cs (docs/9701). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object WorkwakeCheck(string what) { return WksCheck("workwake", what, kWksWake); }
        public static object AlarmclockjobCheck(string what) { return WksCheck("alarmclockjob", what, kWksJob); }
        public static object AlarmclockdayoffCheck(string what) { return WksCheck("alarmclockdayoff", what, kWksOff); }

        // would / fixed / errors are three slots in a row
        static object WksCheck(string sw, string what, int would)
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
            bool rows = WksEarlier(3f, 5f, 9f) == 3f && WksEarlier(float.MaxValue, float.MaxValue, 9f) == 9f && WksNear(23.5f) == 0.5f && WksNear(2f) == 2f
                && WksHolds(true, InteractionPriorityLevel.UserDirected) && WksHolds(true, InteractionPriorityLevel.High) && !WksHolds(false, InteractionPriorityLevel.High)
                && !WksHolds(true, InteractionPriorityLevel.Autonomous) && !WksHolds(true, InteractionPriorityLevel.Privacy);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
