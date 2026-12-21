using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro step for alarmclockrm / alarmclockrmhh (ts3fixes AlarmClockRm.cs, docs/2100, repro alarmclockrm-forced).
    public static partial class Handlers
    {
        static void RegisterReproAlarmClockRm() { Dispatcher.Register("repro_alarmclockrm", ReproAlarmClockRm); }

        const BindingFlags kRacF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        static readonly FieldInfo sRacSims = typeof(AlarmClock).GetField("SimsWithAlarms", kRacF);
        static Type sRacWake;
        static ObjectGuid sRacClock = ObjectGuid.InvalidObjectGuid;
        static readonly List<AlarmHandle> sRacOrphans = new List<AlarmHandle>();

        // repro_alarmclockrm {op}: the selected Sim's wake alarm set and unset on a real alarm clock.
        //   op "setup":   an AlarmClockCheap is made next to the selected Sim (kept across arms) and the Sim's alarm is set on
        //                 it the way EA's SetAlarmClock.Run does (SimsWithAlarms + WakeupAlarmClocks, and when the Sim has no
        //                 wake alarm, sim.AddAlarm(HoursUntilWakeupTime) with an AlarmWakeUp callback, AlwaysPersisted, which
        //                 lands in AlarmManager.Global).
        //   op "trigger": EA's own AlarmClock.RemoveSim(sim) on every clock of the Sim (Unset Alarm). The switch is set by the
        //                 repro's patches steps. Answer: "alarmclockrm trigger sim=<name> orphan_after_unset=<bool>
        //                 wake_chains=<n>"; orphan True is EA's bug (the old handle still pending in AlarmManager.Global).
        //   op "cleanup": removes the orphan handles the trigger saw and the Sim's remaining wake alarm and clock links,
        //                 destroys the clock.
        static object ReproAlarmClockRm(Args a)
        {
            RequireLive();
            string op = a.Str("op", "setup");
            Sim sim = PlumbBob.SelectedActor;
            if (sim == null) throw new McpException("repro_alarmclockrm: no selected Sim");
            Dictionary<string, object> r = new Dictionary<string, object>();
            if (op == "setup")
            {
                AlarmClock c = RacClock(sim);
                RacSet(c, sim);
                r["line"] = "alarmclockrm setup sim=" + sim.FullName + " clock=" + c.ObjectId.Value + " wake_valid=" + (sim.WakeupAlarm != AlarmHandle.kInvalidHandle)
                    + " wake_chains=" + RacChains(sim);
                return r;
            }
            if (op == "trigger")
            {
                AlarmHandle h = sim.WakeupAlarm;
                if (h == AlarmHandle.kInvalidHandle) throw new McpException("repro_alarmclockrm: no wake alarm (run setup first)");
                foreach (IAlarmClock ic in new List<IAlarmClock>(sim.WakeupAlarmClocks))
                {
                    AlarmClock x = ic as AlarmClock;
                    if (x != null) x.RemoveSim(sim);
                }
                bool orphan = AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes) > 0f;
                if (orphan) sRacOrphans.Add(h);
                r["line"] = "alarmclockrm trigger sim=" + sim.FullName + " orphan_after_unset=" + orphan + " wake_chains=" + RacChains(sim);
                r["orphan"] = orphan;
                return r;
            }
            if (op == "cleanup")
            {
                int n = 0;
                foreach (AlarmHandle h in sRacOrphans) { AlarmManager.Global.RemoveAlarm(h); n++; }
                sRacOrphans.Clear();
                AlarmClock c = GameObject.GetObject(sRacClock) as AlarmClock;
                if (c != null && !c.HasBeenDestroyed)
                {
                    List<Sim> sims = sRacSims.GetValue(c) as List<Sim>;
                    if (sims != null && sims.Contains(sim)) c.RemoveSim(sim);
                    c.Destroy();
                }
                sRacClock = ObjectGuid.InvalidObjectGuid;
                r["line"] = "alarmclockrm cleanup orphans_removed=" + n + " wake_chains=" + RacChains(sim);
                return r;
            }
            throw new McpException("repro_alarmclockrm: op must be setup, trigger or cleanup");
        }

        static AlarmClock RacClock(Sim near)
        {
            AlarmClock c = GameObject.GetObject(sRacClock) as AlarmClock;
            if (c != null && !c.HasBeenDestroyed) return c;
            Vector3 p = near.Position + near.ForwardVector * 1.2f;
            c = GlobalFunctions.CreateObject("AlarmClockCheap", p, near.Level, near.ForwardVector) as AlarmClock;
            if (c == null) throw new McpException("repro_alarmclockrm: could not create AlarmClockCheap");
            sRacClock = c.ObjectId;
            return c;
        }

        static Type RacWakeType()
        {
            if (sRacWake != null) return sRacWake;
            foreach (Type n in typeof(AlarmClock).GetNestedTypes(kRacF))
                foreach (Type m in n.GetNestedTypes(kRacF)) if (m.Name == "AlarmWakeUp") sRacWake = m;
            if (sRacWake == null) throw new McpException("repro_alarmclockrm: AlarmWakeUp type not found");
            return sRacWake;
        }

        // the state EA's SetAlarmClock.Run leaves (without the route and animation)
        static void RacSet(AlarmClock c, Sim sim)
        {
            List<Sim> sims = sRacSims.GetValue(c) as List<Sim>;
            if (sims == null) throw new McpException("repro_alarmclockrm: AlarmClock.SimsWithAlarms not found");
            if (sims.Contains(sim)) return;
            sims.Add(sim);
            sim.WakeupAlarmClocks.Add(c);
            if (sim.WakeupAlarm != AlarmHandle.kInvalidHandle) return;
            float num = sim.HoursUntilWakeupTime;
            if (num == float.MaxValue) num = SimClock.HoursUntil(Sim.DefaultWakeupTime);
            object w = Activator.CreateInstance(RacWakeType(), new object[] { sim });
            AlarmTimerCallback cb = (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), w, RacWakeType().GetMethod("AlarmWakeUpCallback", kRacF)); // bind-ok: EA's own AlarmWakeUp callback on a fresh instance, as SetAlarmClock.Run makes it
            sim.WakeupAlarm = sim.AddAlarm(num, TimeUnit.Hours, cb, "Alarm Clock: Wake Up Time", AlarmType.AlwaysPersisted);
        }

        // the Sim's AlarmWakeUp timers in AlarmManager.Global (2 or more = the clock rings twice)
        static int RacChains(Sim sim)
        {
            FieldInfo tf = typeof(AlarmManager).GetField("mTimers", kRacF);
            IDictionary timers = tf != null ? tf.GetValue(AlarmManager.Global) as IDictionary : null;
            if (timers == null) return -1;
            FieldInfo fs = RacWakeType().GetField("mSim", kRacF);
            int n = 0;
            foreach (object list in timers.Values)
            {
                IEnumerable e = list as IEnumerable;
                if (e == null) continue;
                foreach (object t in e)
                {
                    FieldInfo cbf = t.GetType().GetField("CallBack", kRacF);
                    Delegate cb = cbf != null ? cbf.GetValue(t) as Delegate : null;
                    if (cb != null && cb.Target != null && cb.Target.GetType() == RacWakeType() && fs != null && object.ReferenceEquals(fs.GetValue(cb.Target), sim)) n++;
                }
            }
            return n;
        }
    }
}
