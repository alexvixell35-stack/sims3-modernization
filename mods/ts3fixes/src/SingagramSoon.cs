using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // singagramsoon (docs/12648), ON by default (EA bug). No tuning change, nothing new in a save.
    // A robbery, a first romance, a new baby and so on bring the household's singer a sing-a-gram job at 18:00. SingerCareer's listener takes tomorrow only when
    // the whole hour is past 18, so an event between 18:01 and 18:59 asks for "today at 18:00" and the job comes a week later. Here it comes tomorrow at 18:00.
    // EA keeps no handle, so the alarms made during its call are looked at (AlarmManager numbers them in order).
    public static partial class Fixes
    {
        const int kSgs = 121210;  // jobs a week late (off) / moved to tomorrow (on) / errors
        static readonly Type sSgsListener = typeof(SingerCareer).GetNestedType("SingerEventListener", BindingFlags.Public | BindingFlags.NonPublic),
            sSgsTimer = typeof(AlarmManager).GetNestedType("Timer", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sSgsCount = typeof(AlarmManager).GetField("mAlarmCounter", kInstAll), sSgsTimers = typeof(AlarmManager).GetField("mTimers", kInstAll),
            sSgsLot = typeof(AlarmManager).GetField("mLotId", kInstAll),
            sSgsCall = sSgsTimer == null ? null : sSgsTimer.GetField("CallBack", kInstAll);

        static void ApplySingagramSoon()
        {
            if (sSgsListener == null || sSgsCount == null || sSgsTimers == null || sSgsLot == null || sSgsCall == null) { AppliedLog().Add("singagramsoon: not found: SingerEventListener or a field of AlarmManager"); return; }
            Patch(sSgsListener, "ProcessEvent", new Type[] { typeof(Event) }, typeof(SgsHook), "EventHook", "EventOrig");
        }

        // The number of the newest world alarm.
        static uint SgsNewest() { return AlarmManager.Global == null ? 0u : (uint)sSgsCount.GetValue(AlarmManager.Global); }

        static AlarmHandle SgsHandle(uint n) { return new AlarmHandle((ulong)sSgsLot.GetValue(AlarmManager.Global), n); }

        // Is this the alarm that brings a sing-a-gram?
        static bool SgsIs(AlarmHandle h)
        {
            IList l = ((IDictionary)sSgsTimers.GetValue(AlarmManager.Global))[h] as IList;
            Delegate d = l == null || l.Count == 0 ? null : (Delegate)sSgsCall.GetValue(l[0]);
            return d != null && d.Target is SingagramSpawner;
        }

        static void SgsAfter(uint before)
        {
            int[] c = PatchCounters();
            try
            {
                for (uint n = SgsNewest(); n > before; n--)
                {
                    AlarmHandle h = SgsHandle(n);
                    if (!WklLate(h) || !SgsIs(h)) continue;
                    if (!ShortcutOn("singagramsoon")) { c[kSgs]++; continue; }
                    WklTomorrow(h);
                    c[kSgs + 1]++;
                }
            }
            catch (Exception) { c[kSgs + 2]++; }
        }

        public class SgsHook
        {
            public ListenerAction EventHook(Event e)
            {
                uint before = SgsNewest();
                ListenerAction r = EventOrig(e);
                SgsAfter(before);
                return r;
            }
            public ListenerAction EventOrig(Event e) { return ListenerAction.Keep; } // receives SingerCareer.SingerEventListener.ProcessEvent
        }
    }
}
