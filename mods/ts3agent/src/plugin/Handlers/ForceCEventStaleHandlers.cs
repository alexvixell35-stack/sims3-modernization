using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro of ts3fixes ceventstale (repro ceventstale-force, docs/969): a career event alarm that fires after the Sim
    // left the career (Career.LeaveJobNow removes neither event alarm). Test set-up only.
    // ceventstale_force {op: "setup"}: a household Sim with a rabbit-hole career (a jobless household adult joins the first
    //   career with a workplace in this world via EA's AcquireOccupation when none has one); both of the manager's event alarms
    //   are set as CareerEventManager.RollForEvent sets them (Sim.AddAlarm, RunEventDelegate / SureShotEventDelegate, 20 h);
    //   then EA's Career.LeaveJob(false, kQuit). Counters snapshotted.
    // {op: "trigger"}: EA's RunEventDelegate (the day's event alarm callback, the hooked method) run as the alarm runs it; the
    //   facts are read at once (the other event alarm still armed or dropped), then any alarm left is removed (test restore).
    // {op: "read"}: "line" = "ceventstale force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    public static partial class Handlers
    {
        static void RegisterForceCEventStale() { Dispatcher.Register("ceventstale_force", ForceCEventStale); }

        const BindingFlags kFceAll = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static Sim sFceSim;
        static CareerEventManager sFceMgr;
        static int[] sFceC0;
        static string sFceFacts = "", sFceVerdict = "";

        static int[] FceCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 7043) throw new McpException("ceventstale_force: ts3fixes counters 7040-7043 missing (ts3fixes without ceventstale loaded?)");
            return c;
        }

        static FieldInfo FceAlarmField()
        {
            FieldInfo f = typeof(CareerEventManager).GetField("mAlarmHandle", kFceAll);
            if (f == null) throw new McpException("ceventstale_force: CareerEventManager.mAlarmHandle not found");
            return f;
        }

        static Career FceCareer(Sim x)
        {
            if (x == null || x.HasBeenDestroyed || !x.InWorld || x.SimDescription == null || !x.SimDescription.IsHuman) return null;
            Career c = x.SimDescription.Occupation as Career;
            return c != null && !(c is School) && c.CareerLoc != null && c.CareerEventManager != null ? c : null;
        }

        static object ForceCEventStale(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int[] c = FceCounters();
            FieldInfo alarmF = FceAlarmField();
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                Household hh = Household.ActiveHousehold;
                if (hh == null) throw new McpException("ceventstale_force setup: no active household");
                Sim pick = null;
                string how = "had the career";
                foreach (Sim x in hh.AllActors) if (pick == null && FceCareer(x) != null) pick = x;
                if (pick == null)
                {
                    foreach (Sim x in hh.AllActors)
                    {
                        if (pick != null) break;
                        if (x == null || !x.InWorld || !x.SimDescription.IsHuman || !x.SimDescription.YoungAdultOrAdult || x.SimDescription.Occupation != null) continue;
                        foreach (Occupation o in CareerManager.OccupationList)
                        {
                            Career k = o as Career;
                            if (k == null || k is School) continue;
                            CareerLocation loc = Career.FindClosestCareerLocation(x, k.Guid);
                            if (loc == null) continue;
                            AcquireOccupationParameters p = new AcquireOccupationParameters(loc, false, true);
                            p.CharacterImportRequest = false;
                            if (x.AcquireOccupation(p) && FceCareer(x) != null) { pick = x; how = "joined " + k.Guid; break; }
                        }
                    }
                }
                if (pick == null) throw new McpException("ceventstale_force setup: no household Sim with a rabbit-hole career, and no jobless household adult could join one");
                Career job = FceCareer(pick);
                CareerEventManager m = job.CareerEventManager;
                MethodInfo run = typeof(CareerEventManager).GetMethod("RunEventDelegate", kFceAll, null, Type.EmptyTypes, null);
                if (run == null) throw new McpException("ceventstale_force setup: CareerEventManager.RunEventDelegate not found");
                // the two alarms as RollForEvent sets them (an event rolled for today), far enough out not to fire by themselves
                pick.RemoveAlarm((AlarmHandle)alarmF.GetValue(m));
                pick.RemoveAlarm(m.SureShotEventAlarmHandle);
                alarmF.SetValue(m, pick.AddAlarm(20f, TimeUnit.Hours, (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), m, run), "CareerEventManager?", AlarmType.AlwaysPersisted));  // bind-ok: RunEventDelegate is a concrete private method
                m.SureShotEventAlarmHandle = pick.AddAlarm(20f, TimeUnit.Hours, new AlarmTimerCallback(m.SureShotEventDelegate), "SureShotCareerEventAlarm", AlarmType.AlwaysPersisted);
                job.LeaveJob(false, Career.LeaveJobReason.kQuit);  // EA's quit: LeaveJobNow nulls CareerLoc, removes neither alarm
                bool armed = (AlarmHandle)alarmF.GetValue(m) != AlarmHandle.kInvalidHandle && m.SureShotEventAlarmHandle != AlarmHandle.kInvalidHandle;
                if (job.CareerLoc != null || pick.SimDescription.Occupation == job)
                    throw new McpException("ceventstale_force setup: EA's LeaveJob did not leave the career (CareerLoc " + (job.CareerLoc != null) + ", still held " + (pick.SimDescription.Occupation == job) + ")");
                sFceSim = pick; sFceMgr = m;
                sFceC0 = (int[])c.Clone();
                sFceFacts = ""; sFceVerdict = "";
                r["sim"] = pick.FullName;
                r["career"] = job.Guid.ToString();
                r["how"] = how;
                r["alarms_armed_after_leave"] = armed;
                return r;
            }
            if (op == "trigger")
            {
                CareerEventManager m = sFceMgr;
                if (m == null || sFceC0 == null) throw new McpException("ceventstale_force trigger: run setup first");
                MethodInfo run = typeof(CareerEventManager).GetMethod("RunEventDelegate", kFceAll, null, Type.EmptyTypes, null);
                string outcome = "ran";
                AlarmTimerCallback call = (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), m, run);  // bind-ok: RunEventDelegate is a concrete private method; a hooked method through MethodInfo.Invoke throws TargetException
                try { call(); }
                catch (Exception e) { outcome = "EA threw " + e.GetType().Name; }
                bool day = (AlarmHandle)alarmF.GetValue(m) != AlarmHandle.kInvalidHandle, sure = m.SureShotEventAlarmHandle != AlarmHandle.kInvalidHandle;
                sFceFacts = sFceSim.FullName + " (household) left " + m.Career.Guid + ", its event alarm fired: " + outcome + ", the other event alarm (sure-shot) "
                    + (sure ? "still armed" : "dropped") + ", day alarm handle " + (day ? "still set" : "cleared");
                sFceVerdict = sure ? "BROKEN" : "FIXED";
                // test restore: nothing of the left career stays armed
                if (sFceSim != null && !sFceSim.HasBeenDestroyed)
                {
                    sFceSim.RemoveAlarm((AlarmHandle)alarmF.GetValue(m));
                    sFceSim.RemoveAlarm(m.SureShotEventAlarmHandle);
                }
                alarmF.SetValue(m, AlarmHandle.kInvalidHandle);
                m.SureShotEventAlarmHandle = AlarmHandle.kInvalidHandle;
                r["facts"] = sFceFacts;
                return r;
            }
            if (sFceC0 == null) throw new McpException("ceventstale_force read: run setup and trigger first");
            int dWould = c[7041] - sFceC0[7041], dFixed = c[7040] - sFceC0[7040], dErr = c[7042] - sFceC0[7042], dOther = c[7043] - sFceC0[7043];
            bool on = ModOn("ceventstale") == true;
            // the hook must have seen the stale alarm (would or fixed), else the case was not made
            string verdict = sFceVerdict.Length == 0 || dWould + dFixed == 0 ? "NOBUG" : sFceVerdict;
            string line = "ceventstale force (switch " + (on ? "on" : "off") + "): " + (sFceFacts.Length > 0 ? sFceFacts : "not triggered")
                + ", counters would +" + dWould + " fixed +" + dFixed + " cleared +" + dOther + " errors +" + dErr + "; verdict: " + verdict;
            DiagLine(line);
            r["line"] = line;
            r["would"] = dWould; r["fixed"] = dFixed; r["errors"] = dErr;
            return r;
        }
    }
}
