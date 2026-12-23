using System;
using System.Reflection;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // slumberbedtime (tuning kSlumberBedtime, ON by default: it makes EA's bedtime alarm fire when EA meant it to; docs/2541).
    // EA bug fix; the host is usually a household child or teen, and what it gets is EA's own bedtime push.
    //
    // [verified, decompiled SlumberParty / PartyPickerDialog, 1.67] SlumberParty.OnHappening (first guest arrived) schedules
    // the bedtime alarm at Clamp((kHourForSleep - Hours24) * 60 - Minutes60, 0, 1440) minutes, kHourForSleep = 23: the clamp
    // to 0 means "already past bedtime, send them now". The party picker allows slumber start times from 17:00 to 22:00
    // only, so this needs a first guest two hours late (rare). After midnight there the subtraction does not wrap and at 00:30 the alarm lands at
    // 23:00 the next day. CheckIfGuestsNeedToGoHome sends guests home the next day after kHourToGoHome (7) first, so the
    // host is never sent to sleep, guests never go to bed, and the stay-over scoring never applies.
    // Fix: after EA's OnHappening, when Hours24 < kHourToGoHome (the party night is still on and bedtime is overdue), the
    // alarm EA just added is replaced by the same alarm (same callback, name, type and owner) at 0 minutes, which is what
    // EA's clamp gives any arrival between 23:00 and midnight. EA's tunables are read, not changed.
    // Counters: [13410] bedtime alarms moved to now (fixed), [13411] errors, [14160] would: the case was seen with the switch
    // off at run time and EA's alarm was kept (the detection only reads the clock and EA's tunables). Check:
    // SlumberBedtimeCheck (SlumberBedtimeChecks.cs).
    public static partial class Fixes
    {
        const int kSbtMoved = 13410, kSbtErrors = 13411, kSbtWould = 14160;
        static readonly FieldInfo sSbtAlarm = typeof(SlumberParty).GetField("kBedTimeAlarm", kAnyAll);
        static readonly FieldInfo sSbtSleep = typeof(SlumberParty).GetField("kHourForSleep", kAnyAll);
        static readonly FieldInfo sSbtHome = typeof(SlumberParty).GetField("kHourToGoHome", kAnyAll);
        static readonly MethodInfo sSbtCallback = typeof(SlumberParty).GetMethod("MakeHostStartSleeping", kAnyAll);

        static void ApplySlumberBedtime()
        {
            if (!ShortcutOn("slumberbedtime")) return;
            if (sSbtAlarm == null || sSbtSleep == null || sSbtHome == null || sSbtCallback == null) { AppliedLog().Add("slumberbedtime: SlumberParty members not found, not patched"); return; }
            Patch(typeof(SlumberParty), "OnHappening", Type.EmptyTypes, typeof(SbtHook1297), "HappeningHook", "HappeningOrig");
        }

        // Pure (also used by the check): minutes until bedtime. EA's formula, except that an hour before kHourToGoHome
        // (after midnight of the party night) counts as past bedtime, as EA's clamp to 0 does for 23:00-23:59.
        internal static float SbtMinutes(int hour, int minute, int sleepHour, int goHomeHour, bool on)
        {
            if (on && hour < goHomeHour) return 0f;
            return MathUtils.Clamp((sleepHour - hour) * 60 - minute, 0, 1440);
        }

        public class SbtHook1297
        {
            public void HappeningHook()
            {
                HappeningOrig();
                SlumberParty p = (SlumberParty)(object)this;
                try
                {
                    // read-only detection (clock and EA's tunables), the same with the switch on or off
                    int hour = SimClock.Hours24, sleep = (int)sSbtSleep.GetValue(null), home = (int)sSbtHome.GetValue(null);
                    if (SbtMinutes(hour, SimClock.Minutes60, sleep, home, true) != 0f || SbtMinutes(hour, SimClock.Minutes60, sleep, home, false) == 0f) return;
                    if (!ShortcutOn("slumberbedtime")) { PatchCounters()[kSbtWould]++; return; }
                    AlarmHandle old = (AlarmHandle)sSbtAlarm.GetValue(p);
                    if (old == AlarmHandle.kInvalidHandle) return;
                    AlarmTimerCallback cb = (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), p, sSbtCallback);
                    AlarmManager.Global.RemoveAlarm(old);
                    sSbtAlarm.SetValue(p, AlarmManager.Global.AddAlarm(0f, TimeUnit.Minutes, cb, "Send children to bed", AlarmType.AlwaysPersisted, p));
                    PatchCounters()[kSbtMoved]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSbtErrors]++; }
            }
            public void HappeningOrig() { }  // the original
        }
    }
}
