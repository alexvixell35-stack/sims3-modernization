using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // save_census (read only; docs/1016 §5 and §7): what a save keeps when our mod is removed. Adds no alarm, hook or object, so
    // nothing of the agent gets into the save. Sims reset by the load need sim_gone_load armed before it (queue key agentArm).
    //   save_census {clock?: true}   minutes_run: game minutes since the first call in this game; clock: only the time, for waits
    //   alarms.by: callback -> [count, household]. A callback whose declaring class is ours is listed under the game class that
    //     declares the method, so arms with and without the mod compare by the same name; alarms.ours counts those.
    //   plants / food / pregnant: one row each with the alarms that point at it. *_no_alarm and *_double: rows with 0 and with more
    //     than 1. A Sim or lot of unknown scope counts as household.
    public static partial class Handlers
    {
        static void RegisterSaveCensus() { Dispatcher.Register("save_census", SaveCensus); }

        static bool ScHousehold(object o)
        {
            Household ah = Household.ActiveHousehold;
            if (ah == null) return true;
            Sim s = o as Sim;
            Pregnancy p = o as Pregnancy;
            if (p != null) s = LcGet(p, "mMom") as Sim;
            SimDescription d = s != null ? s.SimDescription : o as SimDescription;
            if (p != null || s != null || d != null) return d == null || d.Household == null || d.Household == ah;
            GameObject g = o as GameObject;
            return g != null && (g.LotCurrent == null || g.LotCurrent == ah.LotHome);
        }

        // The game's name of a callback: the hook keeps the method name, so the class that declares it above the target is the game's.
        static string ScName(Delegate cb, out bool ours)
        {
            ours = false;
            MethodInfo m = cb.Method;
            Type t = m.DeclaringType;
            if (t == null) return "?." + m.Name;
            ours = t.FullName.StartsWith("Ts3Fixes") || t.FullName.StartsWith("Ts3Agent");
            if (ours && cb.Target != null)
                for (Type b = cb.Target.GetType(); b != null; b = b.BaseType)
                {
                    bool declares = false;
                    foreach (MethodInfo x in b.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        if (x.Name == m.Name) { declares = true; break; }
                    if (declares) return b.FullName + "." + m.Name;
                }
            return t.FullName + "." + m.Name;
        }

        static int ScCount(Dictionary<object, List<string>> byTarget, object o, string method)
        {
            List<string> l;
            int n = 0;
            if (byTarget.TryGetValue(o, out l)) foreach (string s in l) if (s.EndsWith("." + method)) n++;
            return n;
        }

        static double sScFirst = -1;

        static object SaveCensus(Args a)
        {
            RequireLive();
            double now = Math.Round(SimClock.ConvertFromTicks(SimClock.CurrentTicks, TimeUnit.Minutes), 1);
            if (sScFirst < 0) sScFirst = now;
            if (a.Bool("clock", false))
            {
                Dictionary<string, object> c = Util.Obj();
                c["minutes_total"] = now; c["minutes_run"] = now - sScFirst;
                return c;
            }
            Dictionary<string, object> r = Util.Obj(), by = Util.Obj(), alarms = Util.Obj();
            Dictionary<string, int> count = new Dictionary<string, int>(), hh = new Dictionary<string, int>(), own = new Dictionary<string, int>();
            Dictionary<object, List<string>> byTarget = new Dictionary<object, List<string>>();
            int total = 0, hhTotal = 0, oursTotal = 0, nullCb = 0;
            foreach (AlarmManager mgr in AllAlarmManagers())
            {
                IDictionary timers = LcGet(mgr, "mTimers") as IDictionary;
                if (timers == null) continue;
                foreach (object list in timers.Values)
                {
                    IEnumerable l = list as IEnumerable;
                    if (l == null) continue;
                    // a day alarm keeps one timer per weekday under one handle: one alarm
                    Dictionary<string, bool> seen = new Dictionary<string, bool>();
                    foreach (object t in l)
                    {
                        Delegate cb = LcGet(t, "CallBack") as Delegate;
                        if (cb == null) { nullCb++; continue; }
                        bool ours;
                        string name = ScName(cb, out ours);
                        if (seen.ContainsKey(name)) continue;
                        seen[name] = true;
                        total++;
                        LcBump(count, name);
                        if (ours) { oursTotal++; LcBump(own, cb.Method.DeclaringType.FullName + "." + cb.Method.Name); }
                        if (ScHousehold(cb.Target) || (LcGet(t, "ObjectRef") != null && ScHousehold(LcGet(t, "ObjectRef")))) { hhTotal++; LcBump(hh, name); }
                        if (cb.Target == null) continue;
                        List<string> names;
                        if (!byTarget.TryGetValue(cb.Target, out names)) byTarget[cb.Target] = names = new List<string>();
                        names.Add(name);
                    }
                }
            }
            foreach (KeyValuePair<string, int> e in count)
            {
                int h; hh.TryGetValue(e.Key, out h);
                by[e.Key] = new List<object>(new object[] { e.Value, h });
            }
            alarms["total"] = total; alarms["household"] = hhTotal; alarms["ours"] = oursTotal; alarms["null_callback"] = nullCb;
            alarms["ours_by"] = LcTop(own, 60);
            alarms["by"] = by;

            r["minutes_total"] = now; r["minutes_run"] = now - sScFirst;
            ScPlants(r, byTarget);
            ScFood(r, byTarget);
            ScPregnant(r, byTarget);
            int failedHh = 0, failedOther = 0;
            foreach (SimDescription d in sSlFailedSims) if (d == null || ScHousehold(d)) failedHh++; else failedOther++;
            r["resets_armed"] = sSlArmed;
            r["reset_household"] = failedHh;
            r["reset_other"] = failedOther;
            r["alarms"] = alarms;
            return r;
        }

        static void ScPlants(Dictionary<string, object> r, Dictionary<object, List<string>> byTarget)
        {
            List<object> rows = new List<object>();
            int none = 0, twice = 0, hhCount = 0, hhNone = 0;
            foreach (Plant p in Sims3.Gameplay.Queries.GetObjects<Plant>())
            {
                if (p == null || p.HasBeenDestroyed) continue;
                int n = ScCount(byTarget, p, "EvaluatePlantGrowth");
                bool h = ScHousehold(p);
                if (n == 0) none++;
                if (n > 1) twice++;
                if (h) { hhCount++; if (n == 0) hhNone++; }
                Dictionary<string, object> d = Util.Obj();
                d["id"] = Util.Id(p.ObjectId.Value); d["type"] = p.GetType().Name; d["household"] = h; d["alarms"] = n;
                d["state"] = Convert.ToString(LcGet(p, "mGrowthState"));
                d["state_n"] = Convert.ToInt32(LcGet(p, "mGrowthState"));
                d["progress"] = LcGet(p, "GrowthProgress");
                d["evaluated"] = LcGet(p, "mLastEvaluationTime");
                d["dormant"] = LcGet(p, "mDormant");
                if (h || rows.Count < 40) rows.Add(d);  // the household rows are compared, the rest is a sample
            }
            r["plants_no_alarm"] = none; r["plants_double"] = twice;
            r["household_plants"] = hhCount; r["household_plants_no_alarm"] = hhNone;
            r["plants"] = rows;
        }

        static void ScFood(Dictionary<string, object> r, Dictionary<object, List<string>> byTarget)
        {
            int all = 0, alarm = 0, hhAll = 0, hhAlarm = 0;
            foreach (PreparedFood f in Sims3.Gameplay.Queries.GetObjects<PreparedFood>())
            {
                if (f == null || f.HasBeenDestroyed) continue;
                bool h = ScHousehold(f), on = ScCount(byTarget, f, "ForceSpoil") > 0;
                all++; if (on) alarm++;
                if (h) { hhAll++; if (on) hhAlarm++; }
            }
            r["food"] = all; r["food_spoil_alarms"] = alarm;
            r["household_food"] = hhAll; r["household_food_spoil_alarms"] = hhAlarm;
        }

        static void ScPregnant(Dictionary<string, object> r, Dictionary<object, List<string>> byTarget)
        {
            List<object> rows = new List<object>();
            int noAlarm = 0;
            foreach (Household house in Household.sHouseholdList)
                foreach (SimDescription d in house.AllSimDescriptions)
                {
                    Pregnancy p = d != null ? d.Pregnancy : null;
                    if (p == null) continue;
                    List<string> names;
                    byTarget.TryGetValue(p, out names);
                    bool h = ScHousehold(d);
                    if (h && names == null) noAlarm++;
                    Dictionary<string, object> o = Util.Obj();
                    o["sim"] = d.FullName; o["household"] = h; o["hours_left"] = p.HoursUntilBirth;
                    List<object> l = new List<object>();
                    if (names != null) foreach (string s in names) l.Add(s);
                    o["alarms"] = l;
                    rows.Add(o);
                }
            r["household_pregnant_no_alarm"] = noAlarm;
            r["pregnant"] = rows;
        }
    }
}
