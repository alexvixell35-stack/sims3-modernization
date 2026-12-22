using System;
using System.Reflection;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // hiddenroomambience (tuning kHiddenRoomAmbience, ON; docs/4603). [verified, decompiled HiddenRoomMarker, SeasonsManager]
    // A Bridgeport hidden-room marker with an ambient sound type switches between its day and night loops on two daily
    // alarms, armed once in InitializeSound (OnBecameActiveLot, placement) at World.GetSunriseTime() + kDaySoundsDelta and
    // World.GetSunsetTime() + kNightSoundsDelta. With Seasons, SeasonsManager.Update moves sunrise and sunset every tick
    // (WeatherControl.SetSunriseAndSunsetTimeOffsets), but the alarms keep the hours of the day the lot became active, so on
    // a lot that stays active (the player's apartment) the loops drift from the light for the rest of the session.
    // Fix: after each switch (StartDaySound / StartNightSound) the other alarm is moved to today's hour when it is more than
    // a Sim minute off; EA's tunings and callbacks are reused, nothing else changes.
    // Counters 41260-41269: 41260 alarm moved / 41261 would / 41262 errors / 41263 already right; 41264-41269 spare.
    public static partial class Fixes
    {
        const int kHraMoved = 41260, kHraWould = 41261, kHraErr = 41262, kHraOk = 41263;
        static FieldInfo sHraDay, sHraNight;
        static MethodInfo sHraStartDay, sHraStartNight;

        static void ApplyHiddenRoomAmbience()
        {
            if (!ShortcutOn("hiddenroomambience")) return;
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic;
            Type t = typeof(HiddenRoomMarker);
            sHraDay = t.GetField("mDayAlarmHandle", inst);
            sHraNight = t.GetField("mNightAlarmHandle", inst);
            sHraStartDay = t.GetMethod("StartDaySound", inst, null, Type.EmptyTypes, null);
            sHraStartNight = t.GetMethod("StartNightSound", inst, null, Type.EmptyTypes, null);
            if (sHraDay == null || sHraNight == null || sHraStartDay == null || sHraStartNight == null)
            {
                AppliedLog().Add("hiddenroomambience: HiddenRoomMarker private members not found, not patched");
                return;
            }
            Patch(typeof(HiddenRoomMarker), "StartDaySound", Type.EmptyTypes, typeof(HraHook), "DayHook", "DayOrig");
            Patch(typeof(HiddenRoomMarker), "StartNightSound", Type.EmptyTypes, typeof(HraHook), "NightHook", "NightOrig");
        }

        // Pure (also used by the check): hours apart on a 24 h clock, and whether an alarm armed at `armed` should move to `want`.
        internal static bool HraOff(float armed, float want)
        {
            float d = Math.Abs(armed - want) % 24f;
            if (d > 12f) d = 24f - d;
            return d > 1f / 60f;
        }

        // Re-arms the marker's day (day == true) or night alarm at today's hour when it drifted. Also used by the force step.
        public static int HraRearm(HiddenRoomMarker m, bool day)
        {
            int[] c = PatchCounters();
            try
            {
                FieldInfo f = day ? sHraDay : sHraNight;
                if (m == null || f == null || m.HasBeenDestroyed) return 0;
                AlarmHandle h = (AlarmHandle)f.GetValue(m);
                if (h == AlarmHandle.kInvalidHandle) return 0;
                float want = day ? World.GetSunriseTime() + HiddenRoomMarker.kDaySoundsDelta : World.GetSunsetTime() + HiddenRoomMarker.kNightSoundsDelta;
                float armed = (SimClock.HoursPassedOfDay + m.GetTimeLeft(h, TimeUnit.Hours)) % 24f;
                if (!HraOff(armed, want)) { c[kHraOk]++; return 0; }
                if (!ShortcutOn("hiddenroomambience")) { c[kHraWould]++; return 0; }
                MethodInfo cb = day ? sHraStartDay : sHraStartNight;
                AlarmTimerCallback call = (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), m, cb);
                m.RemoveAlarm(h);
                f.SetValue(m, m.AddAlarmDay(want, DaysOfTheWeek.All, call, day ? "HiddenRoom: Start Day Sounds" : "HiddenRoom: Start Night Sounds", AlarmType.NeverPersisted));
                c[kHraMoved]++;
                return 1;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kHraErr]++; return -1; }
        }

        public class HraHook
        {
            public void DayHook()
            {
                DayOrig();
                if (!OnWorker()) HraRearm((HiddenRoomMarker)(object)this, false);
            }
            public void DayOrig() { } // receives HiddenRoomMarker.StartDaySound's original body
            public void NightHook()
            {
                NightOrig();
                if (!OnWorker()) HraRearm((HiddenRoomMarker)(object)this, true);
            }
            public void NightOrig() { } // receives HiddenRoomMarker.StartNightSound's original body
        }
    }
}
