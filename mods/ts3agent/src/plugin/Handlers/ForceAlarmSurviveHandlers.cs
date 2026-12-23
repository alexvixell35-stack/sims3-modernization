using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;

namespace Ts3Agent
{
    // Forced repros for docs/12300 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // alarmsurvive: two alarms of our own. agingsteps: EA's daily pass with aging off (nobody has a birthday), after the first Sim of the
    // list got a broken midlife crisis record; undo gives him his own back. In a new world no Sim has a count of days in his age yet
    // (int.MaxValue, which EA never counts up): the two get a count for the test.
    public static partial class Handlers
    {
        static void RegisterForceAlarmSurvive()
        {
            Dispatcher.Register("alarmsurvive_force", delegate (Args a) { return FalRun(a, 0); });
            Dispatcher.Register("agingsteps_force", delegate (Args a) { return FalRun(a, 1); });
        }

        static readonly string[] kFalSwitch = { "alarmsurvive", "agingsteps" };
        static readonly int[] kFalWould = { 110000, 110003 };
        const BindingFlags kFalAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFalBase;
        static bool sFalSet;
        delegate void FalVoidFn();
        static object FalGet(object o, Type t, string f) { return t.GetField(f, kFalAll).GetValue(o); }
        static void FalSet(object o, Type t, string f, object v) { t.GetField(f, kFalAll).SetValue(o, v); }
        static Delegate FalFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFalAll)); }  // bind-ok: EA's concrete methods
        static readonly int[] sFalRuns = new int[2];
        static readonly AlarmHandle[] sFalAlarm = new AlarmHandle[] { AlarmHandle.kInvalidHandle, AlarmHandle.kInvalidHandle };
        static SimDescription sFalFirst, sFalLast;
        static MidlifeCrisisManager sFalOld;
        static bool sFalSwapped;
        static int sFalDays, sFalFirstWas, sFalLastWas;

        static object FalRun(Args a, int part)
        {
            RequireLive();
            string sw = kFalSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FalUndo(); sFalSet = true; FalSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFalSet; FalUndo(); return r; }
            if (!sFalSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 110005) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFalBase = (int[])c.Clone(); FalTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFalBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFalWould[part];
            int would = c[ws] - sFalBase[ws], fixd = c[ws + 1] - sFalBase[ws + 1], err = c[ws + 2] - sFalBase[ws + 2];
            bool bug;
            string detail = FalRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FalSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFalSwitch[part];
            switch (sw)
            {
                case "agingsteps":
                {
                    List<AgingState> all = (List<AgingState>)FalGet(AgingManager.Singleton, typeof(AgingManager), "AgingStates");
                    foreach (AgingState s in all)
                    {
                        SimDescription d = s == null ? null : (SimDescription)FalGet(s, typeof(AgingState), "SimDescription");
                        if (d == null) continue;
                        if (sFalFirst == null) sFalFirst = d;
                        else if (!d.YoungAdult) sFalLast = d;  // a young adult could graduate on the test day
                    }
                    if (sFalFirst == null || sFalLast == null || sFalFirst == sFalLast) throw new McpException("fewer than two Sims in the list of the aging manager: " + all.Count + " entries");
                    sFalFirstWas = sFalFirst.UserDaysInCurrentAge; sFalLastWas = sFalLast.UserDaysInCurrentAge;
                    sFalOld = sFalFirst.MidlifeCrisisManager; sFalSwapped = true;
                    sFalFirst.UserDaysInCurrentAge = 3; sFalLast.UserDaysInCurrentAge = 3;
                    sFalFirst.MidlifeCrisisManager = new MidlifeCrisisManager(null, false);  // a broken one: its daily update throws
                    break;
                }
            }
        }

        static void FalTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFalSwitch[part];
            switch (sw)
            {
                case "alarmsurvive":
                {
                    sFalRuns[0] = sFalRuns[1] = 0;
                    sFalAlarm[0] = AlarmManager.Global.AddAlarmRepeating(2f, TimeUnit.Minutes, delegate { if (++sFalRuns[0] == 1) throw new InvalidOperationException("alarmsurvive test, once"); }, 5f, TimeUnit.Minutes, "alarmsurvive test 1", AlarmType.NeverPersisted, null);
                    sFalAlarm[1] = AlarmManager.Global.AddAlarmRepeating(2f, TimeUnit.Minutes, delegate { sFalRuns[1]++; throw new InvalidOperationException("alarmsurvive test, always"); }, 5f, TimeUnit.Minutes, "alarmsurvive test 2", AlarmType.NeverPersisted, null);
                    break;
                }
                case "agingsteps":
                {
                    sFalDays = sFalLast.UserDaysInCurrentAge;
                    AgingManager m = AgingManager.Singleton;
                    object was = FalGet(m, typeof(AgingManager), "mEnabled");
                    FalSet(m, typeof(AgingManager), "mEnabled", false);  // EA's branch without birthdays: only the daily update of every Sim
                    FalVoidFn day = (FalVoidFn)FalFn(typeof(FalVoidFn), m, typeof(AgingManager), "DayPassedCallback");
                    try { day(); }
                    catch (NullReferenceException) { r["ended"] = "the daily pass ended with an error"; }
                    finally { FalSet(m, typeof(AgingManager), "mEnabled", was); }
                    break;
                }
            }
        }

        static string FalRead(int part, out bool bug)
        {
            if (kFalSwitch[part] == "alarmsurvive")
            {
                bug = sFalRuns[0] == 1 && sFalRuns[1] == 1;
                bool left = AlarmManager.Global.GetTimeLeft(sFalAlarm[1], TimeUnit.Seconds) > 0f;
                if (!bug && (sFalRuns[0] < 4 || sFalRuns[1] != 3 || left)) throw new McpException("neither EA's outcome nor ours: runs " + sFalRuns[0] + " and " + sFalRuns[1] + ", second alarm still there " + left);
                return "an alarm that fails once ran " + sFalRuns[0] + " times, one that always fails " + sFalRuns[1] + " times";
            }
            bug = sFalLast.UserDaysInCurrentAge == sFalDays;
            return "the first Sim of the list fails; days in this age of the last one: " + sFalDays + " then " + sFalLast.UserDaysInCurrentAge;
        }

        static void FalUndo()
        {
            for (int n = 0; n < 2; n++)
            {
                AlarmManager.Global.RemoveAlarm(sFalAlarm[n]);
                sFalAlarm[n] = AlarmHandle.kInvalidHandle;
            }
            if (sFalSwapped)
            {
                sFalFirst.MidlifeCrisisManager = sFalOld;
                sFalFirst.UserDaysInCurrentAge = sFalFirstWas; sFalLast.UserDaysInCurrentAge = sFalLastWas;
            }
            sFalSwapped = false; sFalFirst = null; sFalLast = null; sFalOld = null;
            sFalSet = false; sFalBase = null;
        }
    }
}
