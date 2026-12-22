using System;
using System.Reflection;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // datecallhours (tuning kDateCallHours, ON by default: it keeps EA's own calling window; docs/3011).
    //
    // [verified, decompiled Sims3.Gameplay.Socializing.AttractionNPCBehaviorController.SetDateAlarm] The attraction date
    // call alarm is set for tomorrow. When tomorrow is a work day of the selectable Sim's occupation the hour is
    // FinishTime + [1, 3] (kDateHoursToCallAfterWork), with no clamp; otherwise it is PhoneService's calling window
    // [HourItsTooEarlyToCall, HourItsTooLateToCall]. FinishTime is (start + day length) % 24, so a work day ending at 22:00
    // or later gives 23:00-26:59: past the window (6-24 as shipped), and from 24 on the alarm lands in the small hours of the day after
    // tomorrow (AlarmManager.AddAlarmDay adds the hour to the day's start). A night shift ending at 00:00-02:59 gives a call
    // before 04:00.
    // Fix: after EA's body the alarm's hour (counted from tomorrow's start, as EA counts it) is read back; when it lies
    // outside PhoneService's window (read at run time, no tuning changed) the alarm is set again for tomorrow at that hour
    // clamped into the window, with EA's own callback, name and type. Calls already in the window are left alone.
    //
    // Counters: [31690] would (an alarm outside the window, runtime switch off), [31691] fixed (alarm moved into the window),
    // [31692] errors, 31693 spare. Check: DateCallHoursChecks.cs.
    public static partial class Fixes
    {
        const int kDchWould = 31690, kDchFixed = 31691, kDchErrors = 31692;
        const float kDchSlack = 1f / 60f;  // one sim minute: tick rounding of EA's own in-window hours
        static FieldInfo sDchHandle;
        static MethodInfo sDchCallback;

        static void ApplyDateCallHours()
        {
            if (!ShortcutOn("datecallhours")) return;
            const BindingFlags all = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            sDchHandle = typeof(AttractionNPCBehaviorController).GetField("mDateAlarmHandle", all);
            sDchCallback = typeof(AttractionNPCBehaviorController).GetMethod("AttractionDateAlarm", all, null, Type.EmptyTypes, null);
            if (sDchHandle == null || sDchCallback == null) { AppliedLog().Add("datecallhours: mDateAlarmHandle / AttractionDateAlarm not found, not patched"); return; }
            Patch(typeof(AttractionNPCBehaviorController), "SetDateAlarm", Type.EmptyTypes, typeof(DchHook), "SetHook", "SetOrig");
        }

        // Pure (also used by the check): the hour EA's alarm should have, given the hour it got (from tomorrow's start).
        // Returns the same value when it is inside [early, late] (one minute of slack), else the nearest window end.
        internal static float DchClamp(float hour, float early, float late)
        {
            if (hour >= early - kDchSlack && hour <= late + kDchSlack) return hour;
            return hour < early ? early : late;
        }

        public class DchHook
        {
            public void SetHook()
            {
                SetOrig();
                int[] c = PatchCounters();
                try
                {
                    AlarmHandle h = (AlarmHandle)sDchHandle.GetValue(this);
                    if (h == AlarmHandle.kInvalidHandle) return;  // EA set none (date calls rejected too often)
                    DaysOfTheWeek tomorrow = SimClock.DayAfter(SimClock.CurrentDayOfWeek);
                    float toTomorrow = SimClock.ConvertFromTicks(SimClock.GetTicksToNext(tomorrow), TimeUnit.Hours);
                    float hour = AlarmManager.Global.GetTimeLeft(h, TimeUnit.Hours) - toTomorrow;
                    float early = PhoneService.HourItsTooEarlyToCall, late = PhoneService.HourItsTooLateToCall;
                    float want = DchClamp(hour, early, late);
                    if (want == hour) return;
                    if (!ShortcutOn("datecallhours")) { c[kDchWould]++; return; }
                    AlarmTimerCallback cb = (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), this, sDchCallback);
                    AlarmManager.Global.RemoveAlarm(h);
                    sDchHandle.SetValue(this, AlarmManager.Global.AddAlarmDayNonRepeating(want, tomorrow, cb, "Attraction Date Alarm", AlarmType.AlwaysPersisted, (IAlarmOwner)(object)this));
                    c[kDchFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kDchErrors]++; }
            }

            public void SetOrig() { } // receives AttractionNPCBehaviorController.SetDateAlarm's original body
        }
    }
}
