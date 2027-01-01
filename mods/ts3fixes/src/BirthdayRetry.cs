using System;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2309 birthdayretry: on a birthday without a cake EA tries the age-up every 15 minutes, because it does nothing while the Sim is at work,
    //   at the birthday party or while another Sim ages up. NRaas Overwatch (v123, CleanupAging) sets the alarm again after each load, but as a
    //   one-time alarm, so a Sim who is busy at that minute stays in the old age for another day. Here the alarm repeats again.
    public static partial class Fixes
    {
        static readonly FieldInfo sBdrAlarm = typeof(AgingState).GetField("AgeTransitionWithoutCakeAlarm", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sBdrDesc = typeof(AgingState).GetField("SimDescription", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly MethodInfo sBdrCallback = typeof(AgingState).GetMethod("AgeTransitionWithoutCakeCallback", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);

        static void ApplyBirthdayRetry()
        {
            if (sBdrAlarm != null && sBdrDesc != null && sBdrCallback != null) Patch(typeof(AgingState), "AgeTransitionWithoutCakeCallback", Type.EmptyTypes, typeof(BdrHook), "RetryHook", "RetryOrig");
        }

        // While its callback runs a repeating alarm has up to 15 minutes left, and a one-time alarm is gone. An elder's alarm (death of old age) is meant to ring once.
        static void BdrRepeat(AgingState st)
        {
            SimDescription sd = (SimDescription)sBdrDesc.GetValue(st);
            AlarmHandle h = (AlarmHandle)sBdrAlarm.GetValue(st);
            if (sd == null || sd.Elder || h == AlarmHandle.kInvalidHandle || !AgingManager.Singleton.Enabled || AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes) > 0f) return;
            h = AlarmManager.Global.AddAlarmRepeating(15f, TimeUnit.Minutes, (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), st, sBdrCallback), 15f, TimeUnit.Minutes, "The Cake is a Lie", AlarmType.AlwaysPersisted, sd);
            AlarmManager.Global.AlarmWillYield(h);
            sBdrAlarm.SetValue(st, h);
        }

        public class BdrHook
        {
            public void RetryHook()
            {
                object o = this;
                // before EA's body: a finished age-up cancels the alarm that stands in the field
                if (ShortcutOn("birthdayretry")) BdrRepeat((AgingState)o);
                RetryOrig();
            }

            public void RetryOrig() { }   // receives EA's body
        }
    }
}
