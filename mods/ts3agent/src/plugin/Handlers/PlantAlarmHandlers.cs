using System;
using System.Collections;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // plant_alarm (repro plant-alarm-repair, docs/1016 §9): the daily growth alarm of every plant in the world.
    //   {op: "drop", lost_hours: 240}  FORCED: takes the alarm of @plant0 (the first plant of the last garden_plant call) out of its
    //                                  manager: the plant keeps its handle, the timer is gone (the state plantalarmrepair looks for).
    //                                  Its last evaluation is set lost_hours back, as after that many hours without the alarm.
    //   {op: "mark"}  read, then remember which plants lost the alarm (handle set, no timer) and the state of all the others
    //   {op: "read"}  compare with the mark; new_handle of a lost plant: since the last mark or keep
    //   {op: "keep"}  read, then remember the handles
    //   home.control, npc.control: the nearest healthy plant of the same kind on the same lot, read only; control_same: the lost
    //   plant has its state and progress. No such plant: both are left out, so a check on them fails.
    //   repair_log: the plantalarmrepair lines of the fix log (it keeps 40 lines and is not in ts3native.log); drop, mark and
    //   keep take them out, so each load is judged by its own line.
    // The mark is static: it lives through load_save in one game session; "read" and "keep" without a mark fail.
    public static partial class Handlers
    {
        sealed class PlAlarm { public object Handle; public float Evaluated; public int State; }
        static Dictionary<ulong, PlAlarm> sPlMark, sPlPrev;
        static Dictionary<ulong, bool> sPlLost;

        static void RegisterPlantAlarm() { Dispatcher.Register("plant_alarm", PlantAlarmCmd); }

        static object PlantAlarmCmd(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "drop") return PlDrop(a);
            if (op != "mark" && op != "read" && op != "keep") throw new McpException("op: drop, mark, read or keep");
            if (op != "mark" && sPlMark == null) throw new McpException("plant_alarm " + op + " before mark");
            Dictionary<ulong, int> alarms = PlCount();
            Dictionary<ulong, PlAlarm> now = new Dictionary<ulong, PlAlarm>();
            Dictionary<ulong, bool> lost = new Dictionary<ulong, bool>();
            List<Plant> plants = new List<Plant>();
            int missing = 0, doubled = 0;
            foreach (Plant p in Sims3.Gameplay.Queries.GetObjects<Plant>())
            {
                if (p == null || p.HasBeenDestroyed) continue;
                ulong id = p.ObjectId.Value;
                PlAlarm s = new PlAlarm();
                s.Handle = LcGet(p, "mDailyEvaluatePlantGrowthAlarm"); s.Evaluated = (float)LcGet(p, "mLastEvaluationTime"); s.State = Convert.ToInt32(LcGet(p, "mGrowthState"));
                now[id] = s; plants.Add(p);
                int n; alarms.TryGetValue(id, out n);
                if (n == 0 && !AlarmHandle.kInvalidHandle.Equals(s.Handle)) { missing++; lost[id] = true; }
                if (n > 1) doubled++;
            }
            if (op == "mark") { sPlMark = now; sPlLost = lost; sPlPrev = now; }
            Dictionary<string, object> r = Util.Obj();
            r["plants"] = plants.Count; r["missing"] = missing; r["doubled"] = doubled; r["lost"] = sPlLost.Count;
            int homeN = 0, npcN = 0, healthy = 0, handle = 0, evaluated = 0, gone = 0, added = 0;
            foreach (Plant p in plants)
            {
                ulong id = p.ObjectId.Value;
                PlAlarm s = now[id], m, v;
                if (!sPlMark.TryGetValue(id, out m)) { added++; continue; }
                if (!sPlLost.ContainsKey(id))
                {
                    healthy++;
                    if (!m.Handle.Equals(s.Handle)) handle++;
                    if (m.Evaluated != s.Evaluated) evaluated++;
                    continue;
                }
                bool home = p.LotCurrent != null && p.LotCurrent.Household == Household.ActiveHousehold;
                if (home) homeN++; else npcN++;
                Dictionary<string, object> d = Util.Obj();
                int n; alarms.TryGetValue(id, out n);
                d["alarms"] = n;
                d["new_handle"] = !sPlPrev.TryGetValue(id, out v) || !v.Handle.Equals(s.Handle);
                d["state"] = s.State; d["stages"] = s.State - m.State;                             // since the mark
                float grown = (float)LcGet(p, "GrowthProgress");
                d["progress"] = grown; d["grown"] = s.State > m.State || grown > 0f; d["water"] = LcGet(p, "mWaterLevel"); d["dormant"] = LcGet(p, "mDormant");
                d["evaluated_hours_ago"] = SimClock.ElapsedTime(TimeUnit.Hours) - s.Evaluated;
                Plant c = PlControl(p, plants);
                if (c != null)
                {
                    PlAlarm cs = now[c.ObjectId.Value];
                    Dictionary<string, object> o = Util.Obj();
                    float cg = (float)LcGet(c, "GrowthProgress");
                    o["id"] = Util.Id(c.ObjectId.Value); o["state"] = cs.State; o["stages"] = cs.State - sPlMark[c.ObjectId.Value].State;
                    o["progress"] = cg; o["water"] = LcGet(c, "mWaterLevel"); o["evaluated_hours_ago"] = SimClock.ElapsedTime(TimeUnit.Hours) - cs.Evaluated;
                    d["control"] = o; d["control_same"] = cs.State == s.State && cg == grown;
                }
                r[home ? "home" : "npc"] = d;
            }
            foreach (ulong id in sPlMark.Keys) if (!now.ContainsKey(id)) gone++;
            r["home_lost"] = homeN; r["npc_lost"] = npcN;
            r["healthy"] = healthy; r["healthy_new_handle"] = handle; r["healthy_evaluated"] = evaluated; r["gone"] = gone; r["added"] = added;
            r["hour"] = SimClock.Hours24;
            if (op == "keep") sPlPrev = now;
            r["repair_log"] = PlLog(op != "read");
            return r;
        }

        // the nearest plant of p's kind on p's lot that had its alarm at the mark
        static Plant PlControl(Plant p, List<Plant> plants)
        {
            Plant best = null;
            float min = float.MaxValue;
            foreach (Plant q in plants)
            {
                ulong id = q.ObjectId.Value;
                if (q.LotCurrent != p.LotCurrent || q.PlantDef == null || p.PlantDef == null || q.PlantDef.PlantName != p.PlantDef.PlantName
                    || !sPlMark.ContainsKey(id) || sPlLost.ContainsKey(id)) continue;
                float d = (q.Position - p.Position).LengthSqr();
                if (d < min) { min = d; best = q; }
            }
            return best;
        }

        static List<object> PlLog(bool take)
        {
            List<object> r = new List<object>(), log = AppDomain.CurrentDomain.GetData("ts3fixes.recent") as List<object>;
            for (int i = log != null ? log.Count - 1 : -1; i >= 0; i--)
            {
                string s = log[i] as string;
                if (s == null || !s.StartsWith("plantalarmrepair:")) continue;
                r.Insert(0, s);
                if (take) log.RemoveAt(i);
            }
            return r;
        }

        static List<AlarmManager> PlManagers()
        {
            List<AlarmManager> l = new List<AlarmManager>();
            if (AlarmManager.Global != null) l.Add(AlarmManager.Global);
            foreach (Lot lot in LotManager.AllLots) if (lot != null && lot.AlarmManager != null && !l.Contains(lot.AlarmManager)) l.Add(lot.AlarmManager);
            return l;
        }

        // growth alarms per plant: handles, not timers (one handle can hold a timer per weekday)
        static Dictionary<ulong, int> PlCount()
        {
            Dictionary<ulong, int> r = new Dictionary<ulong, int>();
            foreach (AlarmManager m in PlManagers())
            {
                IDictionary timers = LcGet(m, "mTimers") as IDictionary;
                if (timers == null) continue;
                foreach (object list in timers.Values)
                    foreach (object t in (IEnumerable)list)
                    {
                        Delegate cb = LcGet(t, "CallBack") as Delegate;
                        Plant p = cb != null ? cb.Target as Plant : null;
                        if (p == null || cb.Method.Name != "EvaluatePlantGrowth") continue;
                        int n; r.TryGetValue(p.ObjectId.Value, out n); r[p.ObjectId.Value] = n + 1;
                        break;
                    }
            }
            return r;
        }

        static object PlDrop(Args a)
        {
            Plant p = sGardenPlants.Count > 0 ? sGardenPlants[0] : null;
            if (p == null) throw new McpException("no plant: garden_plant first");
            object h = LcGet(p, "mDailyEvaluatePlantGrowthAlarm");
            int before; PlCount().TryGetValue(p.ObjectId.Value, out before);
            if (before != 1) throw new McpException("the plant has " + before + " growth alarms, want 1");
            foreach (AlarmManager m in PlManagers()) m.RemoveAlarm((AlarmHandle)h);
            int after; PlCount().TryGetValue(p.ObjectId.Value, out after);
            if (after != 0 || !h.Equals(LcGet(p, "mDailyEvaluatePlantGrowthAlarm")) || AlarmHandle.kInvalidHandle.Equals(h)) throw new McpException("the alarm is not lost: alarms=" + after);
            LcF(p.GetType(), "mLastEvaluationTime").SetValue(p, SimClock.ElapsedTime(TimeUnit.Hours) - (float)a.Long("lost_hours", 240));
            Dictionary<string, object> r = Util.Obj();
            r["id"] = Util.Id(p.ObjectId.Value); r["forced"] = true; r["alarms"] = after; r["repair_log"] = PlLog(true);
            return r;
        }
    }
}
