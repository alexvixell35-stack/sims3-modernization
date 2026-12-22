using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.StoryProgression;

namespace Ts3Agent
{
    // spmoveinlot_force (repro spmoveinlot-force, docs/4005): EA's "Move In Household" takes a uniform random free lot that
    // passes CanSupportPopulation; neither Lot.Cost against FamilyFunds nor the home's size counts.
    //   {op: "setup"}   picks an NPC household and, among EA's own candidate lots for it (EA's picker and LotHelper rule),
    //                   one the fix does not prefer (dearer than the funds while a cheaper one exists, or more bed spots
    //                   than the best fit). Nothing changes.
    //   {op: "trigger"} builds a MoveInHousehold with EA's own factory, sets its household and that lot by reflection (as
    //                   EA's ctor would have), and runs the fix's adjust step (Fixes.MiAdjust, what the factory hook runs on
    //                   every new action). Execute is never called: nobody moves.
    //   {op: "read"}    line "spmoveinlot force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = the lot is kept, would up; FIXED = a preferred lot, fixed up.
    //   {op: "undo"}    nothing to undo (no world change); clears the picks.
    public static partial class Handlers
    {
        static void RegisterForceSpMoveInLot() { Dispatcher.Register("spmoveinlot_force", ForceSpMoveInLot); }

        static Household sMiHh;
        static Lot sMiFrom, sMiTo;
        static int[] sMiBase, sMiAfter;
        const int kMiWould = 37650, kMiFixed = 37651, kMiErr = 37652;
        const BindingFlags kMiAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        static int[] MiCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kMiErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static MethodInfo MiFixes(string name)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod(name, kMiAll);
                if (m != null) return m;
            }
            throw new McpException("spmoveinlot_force: Ts3Fixes.Fixes." + name + " not found (older ts3fixes package)");
        }

        static object ForceSpMoveInLot(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sMiHh = null; sMiFrom = sMiTo = null; sMiAfter = null;
                MethodInfo cands = MiFixes("MiCandidates"), pref = MiFixes("MiPreferred");
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h.IsSpecialHousehold || h.IsActive) continue;
                    List<Lot> l = (List<Lot>)cands.Invoke(null, new object[] { h });
                    if (l.Count < 2) continue;
                    int[] cost = new int[l.Count], beds = new int[l.Count];
                    for (int i = 0; i < l.Count; i++) { cost[i] = l[i].Cost; Lot.LotMetrics m = default(Lot.LotMetrics); l[i].GetLotMetrics(ref m); beds[i] = m.BedCount; }
                    List<int> best = (List<int>)pref.Invoke(null, new object[] { cost, beds, h.FamilyFunds });
                    for (int i = 0; i < l.Count && sMiFrom == null; i++) if (!best.Contains(i)) sMiFrom = l[i];
                    if (sMiFrom != null) { sMiHh = h; break; }
                }
                if (sMiHh == null) throw new McpException("spmoveinlot_force: no NPC household with an EA candidate lot the fix does not prefer");
                sMiBase = (int[])MiCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["household"] = sMiHh.Name; r["funds"] = sMiHh.FamilyFunds; r["ea_lot"] = sMiFrom.Name; r["ea_lot_cost"] = sMiFrom.Cost;
                return r;
            }
            if (op == "undo") { bool had = sMiHh != null; sMiHh = null; sMiFrom = sMiTo = null; Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sMiHh == null || sMiBase == null) throw new McpException("spmoveinlot_force: run op setup first");
            if (op == "trigger")
            {
                Type t = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.MoveInHousehold");
                Type ft = t == null ? null : t.GetNestedType("Factory", kMiAll);
                FieldInfo lf = t == null ? null : t.GetField("mLotId", kMiAll);
                if (ft == null || lf == null) throw new McpException("spmoveinlot_force: MoveInHousehold+Factory or mLotId not found");
                StoryActionFactory f = (StoryActionFactory)Activator.CreateInstance(ft, true);
                const string key = "Move In Household (new)"; // EA's ctor returns at once for this key: no pick of its own
                MoveInHousehold act = f.CreateAction(new StoryProgressionService.StoryActionCreationParams(key), new ActionTuning(key, 1f, -1)) as MoveInHousehold;
                if (act == null) throw new McpException("spmoveinlot_force: EA's factory built no MoveInHousehold");
                act.HouseholdId = sMiHh.HouseholdId;
                lf.SetValue(act, sMiFrom.LotId);
                sMiBase = (int[])MiCounters().Clone();
                MiFixes("MiAdjust").Invoke(null, new object[] { act });
                sMiAfter = (int[])MiCounters().Clone();
                sMiTo = LotManager.GetLot((ulong)lf.GetValue(act));
                Dictionary<string, object> t2 = Util.Obj();
                t2["lot_after"] = sMiTo == null ? "none" : sMiTo.Name;
                return t2;
            }
            if (op != "read") throw new McpException("spmoveinlot_force: op setup|trigger|read|undo");
            if (sMiAfter == null) throw new McpException("spmoveinlot_force: run op trigger before read");
            int would = sMiAfter[kMiWould] - sMiBase[kMiWould], fx = sMiAfter[kMiFixed] - sMiBase[kMiFixed], err = sMiAfter[kMiErr] - sMiBase[kMiErr];
            bool kept = sMiTo == sMiFrom;
            bool? on = ModOn("spmoveinlot");
            string verdict = err > 0 ? "NOBUG" : kept && would > 0 && fx == 0 ? "BROKEN" : !kept && sMiTo != null && fx > 0 && would == 0 ? "FIXED" : "NOBUG";
            Lot.LotMetrics m1 = default(Lot.LotMetrics), m2 = default(Lot.LotMetrics);
            sMiFrom.GetLotMetrics(ref m1);
            if (sMiTo != null) sMiTo.GetLotMetrics(ref m2);
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "spmoveinlot force (switch " + (on == true ? "on" : "off") + "): " + sMiHh.Name + " (funds " + sMiHh.FamilyFunds + ", " + sMiHh.NumActorMembersCountingPregnancy
                + " members), EA lot cost " + sMiFrom.Cost + " beds " + m1.BedCount + ", lot after " + (sMiTo == null ? "none" : "cost " + sMiTo.Cost + " beds " + m2.BedCount)
                + ", kept = " + kept + "; would " + would + ", fixed " + fx + ", errors " + err + "; verdict: " + verdict;
            res["would_37650"] = would; res["fixed_37651"] = fx; res["errors_37652"] = err;
            return res;
        }
    }
}
