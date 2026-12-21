using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // alarmclockrm / alarmclockrmhh (tunings kAlarmClockRm / kAlarmClockRmHousehold, off by default; docs/2100). EA bug fix
    // in the alarm clock.
    //
    // [verified, decompiled] SetAlarmClock.Run and AlarmWakeUp.AlarmWakeUpCallback add the Sim's wake-up alarm with
    // sim.AddAlarm, which for a Sim goes to AlarmManager.Global (GameObject.AddAlarm), keep it in Sim.WakeupAlarm and re-arm
    // it in the callback while the Sim still has a clock (AlwaysPersisted). When the Sim's last clock goes (Unset Alarm ->
    // AlarmClock.RemoveSim, the clock sold or deleted -> AlarmClock.Dispose, the Sim disposed -> RemoveSim), EA calls the
    // clock's own RemoveAlarm(sim.WakeupAlarm): for an object that is not a Sim, GameObject.RemoveAlarm removes from the
    // clock's lot AlarmManager (every lot has its own), where the handle is not, so nothing is removed, and then sets
    // Sim.WakeupAlarm to kInvalidHandle. The next Set Alarm before the old wake time sees no alarm and adds a second chain;
    // both re-arm themselves, so the clock rings (sound, vibrate, wake) twice every morning, once more per unset/set cycle.
    // Fix: when RemoveSim / Dispose drop the Sim's last clock (EA set Sim.WakeupAlarm to kInvalidHandle), the handle the Sim
    // had is removed from AlarmManager.Global if it is still pending (time left > 0: never the alarm whose callback is
    // running). The wake alarm is persisted Sim data, so household, selected and unknown-scope Sims need alarmclockrmhh.
    //
    // Counters: [10051] orphan wake alarms removed (non-household), [10052] removed (household, alarmclockrmhh),
    // [10053] household Sim left to EA (alarmclockrmhh off), [10054] errors, [16100] would-fix (both switches off,
    // read-only: the orphan alarm EA leaves pending). Check: AlarmClockRmChecks.cs.
    public static partial class Fixes
    {
        static readonly FieldInfo sAcrSims = typeof(AlarmClock).GetField("SimsWithAlarms", BindingFlags.Instance | BindingFlags.NonPublic);

        static void ApplyAlarmClockRm()
        {
            if (sAcrSims == null)
            {
                AppliedLog().Add("alarmclockrm: AlarmClock.SimsWithAlarms not found, not patched");
                return;
            }
            Patch(typeof(AlarmClock), "RemoveSim", typeof(AcrHook), "RemoveSimHook", "RemoveSimOrig");
            Patch(typeof(AlarmClock), "Dispose", typeof(AcrHook), "DisposeHook", "DisposeOrig");
        }

        // ---- decision (also used by the check): 0 = leave, 1 = remove the orphan alarm, 2 = household left to EA ----
        internal static int AcrDecide(bool on, bool onHh, bool household, bool lastClockGone, bool pending)
        {
            if (!lastClockGone || !pending) return 0;
            if (household) return onHh ? 1 : (on ? 2 : 0);
            return on ? 1 : 0;
        }

        // h: the Sim's wake alarm before EA's body ran
        static void AcrAfter(Sim sim, AlarmHandle h)
        {
            if (sim == null || h == AlarmHandle.kInvalidHandle) return;
            AlarmManager g = AlarmManager.Global;
            if (g == null) return;
            bool hh = IsPlayerSim(sim);
            int d = AcrDecide(ShortcutOn("alarmclockrm"), ShortcutOn("alarmclockrmhh"), hh,
                sim.WakeupAlarm == AlarmHandle.kInvalidHandle, g.GetTimeLeft(h, TimeUnit.Minutes) > 0f);
            if (d == 2) { PatchCounters()[10053]++; return; }
            if (d != 1) return;
            g.RemoveAlarm(h);
            PatchCounters()[hh ? 10052 : 10051]++;
        }

        // switches off: count, read-only, the orphan wake alarm EA leaves pending in AlarmManager.Global ([16100] would)
        static void AcrWould(Sim sim, AlarmHandle h)
        {
            if (sim == null || h == AlarmHandle.kInvalidHandle) return;
            AlarmManager g = AlarmManager.Global;
            if (g == null) return;
            if (sim.WakeupAlarm == AlarmHandle.kInvalidHandle && g.GetTimeLeft(h, TimeUnit.Minutes) > 0f) PatchCounters()[16100]++;
        }

        public class AcrHook
        {
            public void RemoveSimHook(Sim sim)
            {
                if (sim == null)
                {
                    RemoveSimOrig(sim);
                    return;
                }
                if (!ShortcutOn("alarmclockrm") && !ShortcutOn("alarmclockrmhh"))
                {
                    AlarmHandle h0 = sim.WakeupAlarm;
                    RemoveSimOrig(sim);
                    try { AcrWould(sim, h0); }
                    catch (Exception) { PatchCounters()[10054]++; }
                    return;
                }
                AlarmHandle h = sim.WakeupAlarm;
                RemoveSimOrig(sim);
                try { AcrAfter(sim, h); }
                catch (Exception) { PatchCounters()[10054]++; }
            }
            public void RemoveSimOrig(Sim sim) { } // receives AlarmClock.RemoveSim's original body

            public void DisposeHook()
            {
                List<KeyValuePair<Sim, AlarmHandle>> before = null;
                bool on = ShortcutOn("alarmclockrm") || ShortcutOn("alarmclockrmhh");
                try
                {
                    object st = this;
                    List<Sim> sims = sAcrSims.GetValue(st) as List<Sim>;
                    if (sims != null)
                    {
                        before = new List<KeyValuePair<Sim, AlarmHandle>>();
                        foreach (Sim s in sims)
                            if (s != null) before.Add(new KeyValuePair<Sim, AlarmHandle>(s, s.WakeupAlarm));
                    }
                }
                catch (Exception) { PatchCounters()[10054]++; before = null; }
                DisposeOrig();
                if (before == null) return;
                foreach (KeyValuePair<Sim, AlarmHandle> p in before)
                {
                    try { if (on) AcrAfter(p.Key, p.Value); else AcrWould(p.Key, p.Value); }
                    catch (Exception) { PatchCounters()[10054]++; }
                }
            }
            public void DisposeOrig() { } // receives AlarmClock.Dispose's original body
        }
    }
}
