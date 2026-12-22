using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.StoryProgression;

namespace Ts3Agent
{
    // spmergelot_force (repro spmergelot-force, docs/4004): EA's MergeHouseholds.IsValid lets two households merge into a
    // home that cannot hold them (EA's own Lot.CanSupportPopulation, which every other story move-in asks).
    //   {op: "setup"}   picks two NPC households A (on a home lot) and B, not partners, that EA lets merge
    //                   (A.CanMergeWithHousehold(B)) but whose sum does not fit A's home. Nothing changes.
    //   {op: "trigger"} builds a MergeHouseholds with EA's own factory, points it at A (kept) and B by reflection, and calls
    //                   its IsValid (the call TryOneAction makes before scoring and before Execute). Execute is never called.
    //   {op: "read"}    line "spmergelot force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = IsValid true (EA), would up; FIXED = IsValid false, fixed up.
    //   {op: "undo"}    nothing to undo (no world change); clears the picks.
    public static partial class Handlers
    {
        static void RegisterForceSpMergeLot() { Dispatcher.Register("spmergelot_force", ForceSpMergeLot); }

        static Household sMlA, sMlB;
        static int[] sMlBase, sMlAfter;
        static int sMlValid = -1, sMlN, sMlBeds;
        const int kMlWould = 37640, kMlFixed = 37641, kMlErr = 37642;

        static int[] MlCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kMlErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool MlPartnersA(Household a, Household b)
        {
            foreach (SimDescription x in a.SimDescriptions)
                foreach (SimDescription y in b.SimDescriptions) if (x != null && y != null && x.Partner == y) return true;
            return false;
        }

        static object ForceSpMergeLot(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sMlA = sMlB = null; sMlValid = -1; sMlAfter = null;
                foreach (Household x in Household.sHouseholdList)
                {
                    if (x == null || x.IsSpecialHousehold || x.IsActive || x.LotHome == null) continue;
                    foreach (Household y in Household.sHouseholdList)
                    {
                        if (y == null || y == x || y.IsSpecialHousehold || y.IsActive || !x.CanMergeWithHousehold(y, true) || MlPartnersA(x, y)) continue;
                        int n = x.NumActorMembersCountingPregnancy + y.NumActorMembersCountingPregnancy;
                        if (x.LotHome.CanSupportPopulation(n)) continue;
                        sMlA = x; sMlB = y; sMlN = n; break;
                    }
                    if (sMlA != null) break;
                }
                if (sMlA == null) throw new McpException("spmergelot_force: no NPC household pair EA may merge into a home too small for both");
                Lot.LotMetrics m = default(Lot.LotMetrics);
                sMlA.LotHome.GetLotMetrics(ref m);
                sMlBeds = m.BedCount;
                sMlBase = (int[])MlCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["kept"] = sMlA.Name; r["other"] = sMlB.Name; r["members"] = sMlN; r["bed_spots"] = sMlBeds;
                return r;
            }
            if (op == "undo") { bool had = sMlA != null; sMlA = sMlB = null; Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sMlA == null || sMlBase == null) throw new McpException("spmergelot_force: run op setup first");
            if (op == "trigger")
            {
                const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
                Type t = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.MergeHouseholds");
                Type ft = t == null ? null : t.GetNestedType("Factory", all);
                FieldInfo p = t == null ? null : t.GetField("mPrimaryHouseholdId", all), s = t == null ? null : t.GetField("mSecondaryHouseholdId", all);
                FieldInfo nh = t == null ? null : t.GetField("mNewHousehold", all);
                if (ft == null || p == null || s == null || nh == null) throw new McpException("spmergelot_force: MergeHouseholds+Factory or its fields not found");
                StoryActionFactory f = (StoryActionFactory)Activator.CreateInstance(ft, true);
                StoryAction act = f.CreateAction(new StoryProgressionService.StoryActionCreationParams("Merge Households"), new ActionTuning("Merge Households", 1f, -1));
                if (act == null) throw new McpException("spmergelot_force: EA's factory built no MergeHouseholds");
                p.SetValue(act, sMlA.HouseholdId);
                s.SetValue(act, sMlB.HouseholdId);
                nh.SetValue(act, SimUtils.HouseholdCreationSpec.MakeFromHousehold(sMlA));
                sMlBase = (int[])MlCounters().Clone();
                sMlValid = act.IsValid() ? 1 : 0;
                sMlAfter = (int[])MlCounters().Clone();
                Dictionary<string, object> t2 = Util.Obj();
                t2["valid"] = sMlValid == 1;
                return t2;
            }
            if (op != "read") throw new McpException("spmergelot_force: op setup|trigger|read|undo");
            if (sMlAfter == null) throw new McpException("spmergelot_force: run op trigger before read");
            int would = sMlAfter[kMlWould] - sMlBase[kMlWould], fx = sMlAfter[kMlFixed] - sMlBase[kMlFixed], err = sMlAfter[kMlErr] - sMlBase[kMlErr];
            bool? on = ModOn("spmergelot");
            string verdict = err > 0 ? "NOBUG" : sMlValid == 1 && would > 0 && fx == 0 ? "BROKEN" : sMlValid == 0 && fx > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "spmergelot force (switch " + (on == true ? "on" : "off") + "): " + sMlA.Name + " + " + sMlB.Name + " (" + sMlN + " members, kept home "
                + sMlBeds + " bed spots), IsValid = " + (sMlValid == 1) + "; would " + would + ", fixed " + fx + ", errors " + err + "; verdict: " + verdict;
            res["would_37640"] = would; res["fixed_37641"] = fx; res["errors_37642"] = err;
            return res;
        }
    }
}
