using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Shared by fireworktoday, singagramsoon and boothclosed (docs/12648). EA asks AlarmManager for "today at this hour" when that hour has just
    // passed; AddAlarmDay then takes the same weekday of next week. None of the three alarms can rightly be more than a day away.
    public static partial class Fixes
    {
        internal static bool WklLate(float hoursLeft) { return hoursLeft > 25f; }
        static bool WklLate(AlarmHandle h) { return WklLate(AlarmManager.Global.GetTimeLeft(h, TimeUnit.Hours)); }

        // From this weekday next week to tomorrow, same hour, same alarm.
        static void WklTomorrow(AlarmHandle h) { AlarmManager.Global.UpdateAlarmTime(h, -6f, TimeUnit.Days); }

        // For the checks: puts the clock forward to this hour. The caller puts SimClock.TicksAdvanced back in the same step, so nothing runs in between.
        static void WklClock(float hour)
        {
            float d = hour - SimClock.HoursPassedOfDay;
            if (d < 0f) d += 24f;
            SimClock.TicksAdvanced += SimClock.ConvertToTicks(d, TimeUnit.Hours);
        }
    }
}
