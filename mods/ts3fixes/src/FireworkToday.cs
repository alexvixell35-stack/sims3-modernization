using System;
using System.Reflection;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // fireworktoday (docs/12648), ON by default (EA bug). No tuning change, nothing new in a save.
    // Oasis Landing, Schedule a DigiBlast Show: the menu offers an hour only while it is more than an hour away, but the way to city hall and the 20
    // minutes there can go past it. EA then takes the money, says that the show is taking place, and sets it for the same weekday of next week; until then
    // no other show can be booked. Here: the show comes tomorrow at that hour, and EA's notice comes an hour before it instead of now.
    // A show whose hour is still to come needs nothing: EA's notice comes at once when less than an hour is left.
    public static partial class Fixes
    {
        const int kFwt = 121206;  // shows a week late (off) / moved to tomorrow (on) / errors / notices held back
        static readonly FieldInfo sFwtTime = typeof(CityHall).GetField("mFireworkScheduledTime", kInstAll), sFwtShow = typeof(CityHall).GetField("mFireworkShowAlarm", kInstAll),
            sFwtWarn = typeof(CityHall).GetField("mFireworkWarningAlarm", kInstAll);
        static readonly MethodInfo sFwtNotice = typeof(CityHall.ScheduleFireworkShow).GetMethod("SendFireworkTNS", kInstAll);
        static int sFwtShown;  // notices shown, for the check

        static void ApplyFireworkToday()
        {
            if (sFwtTime == null || sFwtShow == null || sFwtWarn == null || sFwtNotice == null) { AppliedLog().Add("fireworktoday: not found: a firework field of CityHall or SendFireworkTNS"); return; }
            // the notice is held back only where the show is moved too
            if (Patch(typeof(CityHall.ScheduleFireworkShow), "InRabbitHole", Type.EmptyTypes, typeof(FwtHook), "InsideHook", "InsideOrig"))
                Patch(typeof(CityHall.ScheduleFireworkShow), "SendFireworkTNS", Type.EmptyTypes, typeof(FwtHook), "NoticeHook", "NoticeOrig");
        }

        // Has the show's hour passed today? AddAlarmDay still takes today during the first minute (24.0167 in SimClock.GetTicksToNext).
        internal static bool FwtPassed(float now, float show) { return now >= show + 0.0167f; }

        static bool FwtHold(CityHall.ScheduleFireworkShow i)
        {
            try
            {
                if (!ShortcutOn("fireworktoday") || !FwtPassed(SimClock.HoursPassedOfDay, (float)sFwtTime.GetValue(i.Target))) return false;
                PatchCounters()[kFwt + 3]++;
                return true;
            }
            catch (Exception) { PatchCounters()[kFwt + 2]++; return false; }
        }

        static void FwtBooked(CityHall.ScheduleFireworkShow i)
        {
            int[] c = PatchCounters();
            try
            {
                AlarmHandle show = (AlarmHandle)sFwtShow.GetValue(i.Target);
                if (!WklLate(show)) return;
                if (!ShortcutOn("fireworktoday")) { c[kFwt]++; return; }
                WklTomorrow(show);
                // EA's own reminder alarm, for tomorrow
                sFwtWarn.SetValue(i.Target, AlarmManager.Global.AddAlarmDayNonRepeating((float)sFwtTime.GetValue(i.Target) - 1f, SimClock.DayAfter(SimClock.CurrentDayOfWeek),
                    (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), i, sFwtNotice), "TNS alert that firework show begins in an hour", AlarmType.AlwaysPersisted, null));
                c[kFwt + 1]++;
            }
            catch (Exception) { c[kFwt + 2]++; }
        }

        public class FwtHook
        {
            public bool InsideHook()
            {
                bool r = InsideOrig();
                FwtBooked((CityHall.ScheduleFireworkShow)(object)this);
                return r;
            }
            public bool InsideOrig() { return false; } // receives CityHall.ScheduleFireworkShow.InRabbitHole
            public void NoticeHook()
            {
                if (FwtHold((CityHall.ScheduleFireworkShow)(object)this)) return;
                sFwtShown++;
                NoticeOrig();
            }
            public void NoticeOrig() { } // receives CityHall.ScheduleFireworkShow.SendFireworkTNS
        }
    }
}
