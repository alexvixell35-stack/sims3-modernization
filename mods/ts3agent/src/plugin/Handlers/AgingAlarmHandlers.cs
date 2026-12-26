using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // aging_alarm (read only; docs/512 §6): one Sim's aging alarm, to compare before a save and after its reload.
    //   aging_alarm {"due":"young fix"}  the Sim of AgeUpChecks' "due young" (this game process only)
    //   aging_alarm {"id":"123"}         by SimDescriptionId (survives a restart)
    // state: "handle=invalid|valid left=N.NNh|unreadable alarms=N|unreadable oldEnough=True|False|unreadable".
    // alarms counts AgeTransition* timers of this Sim in every AlarmManager, so an alarm whose handle was lost still shows.
    // Then " managers=N scanned=M nullcb=K"; anything that would count short prints alarms=unreadable(reason).
    // A timer with no callback (nullcb) counts short only if its owner is this Sim or cannot be told apart from it.
    public static partial class Handlers
    {
        static void RegisterAgingAlarm() { Dispatcher.Register("aging_alarm", AgingAlarm); }

        static object AgingAlarm(Args a)
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            string due = a.Str("due", ""), id = a.Str("id", "");
            SimDescription sd = null;
            if (due != "")
            {
                Type rec = typeof(AgeUpChecks).GetNestedType("AuDue", all);
                FieldInfo map = typeof(AgeUpChecks).GetField("sAuDue", all);
                IDictionary dues = map == null || rec == null ? null : map.GetValue(null) as IDictionary;
                if (dues == null || !dues.Contains(due)) throw new InvalidOperationException("hollow repro: no due record " + due);
                sd = LcGet(dues[due], "Sim") as SimDescription;
            }
            else foreach (Household h in new List<Household>(Household.sHouseholdList))
                if (h != null) foreach (SimDescription d in h.SimDescriptions) if (d != null && d.SimDescriptionId.ToString() == id) sd = d;
            if (sd == null) throw new InvalidOperationException("hollow repro: no Sim for " + due + id);
            AgingState st = sd.AgingState;
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["id"] = sd.SimDescriptionId.ToString();
            r["name"] = sd.FullName;
            r["age"] = sd.Age.ToString();
            if (st == null) { r["state"] = "unreadable(no aging state)"; return r; }

            string handle = "unreadable", alarms = "unreadable", old = "unreadable";
            try
            {
                AlarmHandle h = (AlarmHandle)typeof(AgingState).GetField("AgeTransitionWithoutCakeAlarm", all).GetValue(st);
                handle = h == AlarmHandle.kInvalidHandle ? "invalid" : "valid";
                if (handle == "valid") handle += " left=" + AlarmManager.Global.GetTimeLeft(h, TimeUnit.Hours).ToString("0.00") + "h";
            }
            catch (Exception) { }
            int managers = 0, scanned = 0, nullcb = 0;
            try { alarms = AgingTimers(st, sd, ref managers, ref scanned, ref nullcb).ToString(); }
            catch (Exception e) { alarms = "unreadable(" + e.Message + ")"; }
            try { old = typeof(AgingManager).GetMethod("SimIsOldEnoughToTransition", all, null, new Type[] { typeof(AgingState) }, null).Invoke(AgingManager.Singleton, new object[] { st }).ToString(); }
            catch (Exception) { }

            r["state"] = "handle=" + handle + " alarms=" + alarms + " oldEnough=" + old + " managers=" + managers + " scanned=" + scanned + " nullcb=" + nullcb;
            return r;
        }

        // AgeTransition* timers of this Sim. Throws rather than count short: a failed lot, a renamed field, an unresolved callback
        // or an empty scan must never read as "alarms=0". Not AllAlarmManagers: it swallows lot errors.
        static int AgingTimers(AgingState st, SimDescription sd, ref int managers, ref int scanned, ref int nullcb)
        {
            if (AlarmManager.Global == null) throw new InvalidOperationException("no global alarm manager");
            List<AlarmManager> mgrs = new List<AlarmManager>();
            mgrs.Add(AlarmManager.Global);
            foreach (object o in LotManager.AllLots)
            {
                Lot l = o as Lot;
                if (l == null) throw new InvalidOperationException("a lot did not resolve");
                AlarmManager m = l.AlarmManager;
                if (m != null && !mgrs.Contains(m)) mgrs.Add(m);
            }
            int n = 0;
            foreach (AlarmManager m in mgrs)
            {
                FieldInfo timers = LcF(m.GetType(), "mTimers");
                IDictionary d = timers == null ? null : timers.GetValue(m) as IDictionary;
                if (d == null) throw new InvalidOperationException("no mTimers");
                managers++;
                foreach (object list in d.Values)
                    foreach (object t in (IEnumerable)list)
                    {
                        FieldInfo fc = LcF(t.GetType(), "CallBack"), fo = LcF(t.GetType(), "ObjectRef");
                        if (fc == null || fo == null) throw new InvalidOperationException("no CallBack or ObjectRef field");
                        Delegate cb = fc.GetValue(t) as Delegate;
                        object owner = fo.GetValue(t);
                        if (cb == null)
                        {
                            nullcb++;
                            Sims3.Gameplay.Actors.Sim actor = owner as Sims3.Gameplay.Actors.Sim;
                            SimDescription od = actor != null ? actor.SimDescription : owner as SimDescription;
                            if (owner == null || owner == st || od == sd || (actor != null && od == null))
                                throw new InvalidOperationException("null callback, owner " + LcTypeName(owner));
                            continue;
                        }
                        string method = LcMethod(cb);
                        if (method == "?") throw new InvalidOperationException("unresolved callback, owner " + LcTypeName(owner));
                        scanned++;
                        if ((cb.Target == st || owner == sd) && method.Contains("AgeTransition")) n++;
                    }
            }
            if (scanned == 0) throw new InvalidOperationException("no alarm scanned");
            return n;
        }
    }
}
