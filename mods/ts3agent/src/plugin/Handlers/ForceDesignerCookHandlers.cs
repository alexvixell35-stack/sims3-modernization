using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.FoodObjects;

namespace Ts3Agent
{
    // designercook_force (repro designercookmetric-force, docs/2226): InteriorDesigner+Renovation.Metric_Trait_NaturalCook scores
    // non-cheap cooking appliances with the food-prep tunable (50) instead of the cooking-appliance one (100).
    //   {op: "setup"}   a Renovation made with EA's own private constructor (no job state, nothing registered) whose action list
    //                   holds one EA Action(appliance, Origin.Bought, ActionType.Moved) for a non-cheap stove / microwave / grill in
    //                   the world (the object is only read, not moved). Notes EA's two tunables and the two expected scores.
    //   {op: "trigger"} takes the counters, calls EA's Metric_Trait_NaturalCook once (bound delegate, through the swap), takes them again.
    //   {op: "read"}    line "designercookmetric force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's counter deltas.
    //                   BROKEN = the score uses the food-prep points (would up, fixed 0); FIXED = the cooking-appliance points (fixed up).
    //   {op: "undo"}    drops the Renovation (it was never registered anywhere).
    public static partial class Handlers
    {
        delegate float DcfMetricFn();
        const int kDcfFixed = 12200, kDcfWould = 12201, kDcfErr = 12202;
        static InteriorDesigner.Renovation sDcfReno;
        static string sDcfFacts;
        static float sDcfOff, sDcfOn, sDcfGot;
        static int[] sDcfBase, sDcfAfter;

        static void RegisterForceDesignerCook() { Dispatcher.Register("designercook_force", ForceDesignerCook); }

        static int[] DcfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 12203) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without DesignerCookMetric.cs)");
            return c;
        }

        static bool DcfCheap(Type t)
        {
            for (; t != null; t = t.BaseType) if (t.Name.Contains("Cheap")) return true;  // EA's test in CalculateMetricPointsForTypeExcludingCheapObjects
            return false;
        }

        static object ForceDesignerCook(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { Dictionary<string, object> u = Util.Obj(); u["undone"] = sDcfReno != null; sDcfReno = null; return u; }
            if (op == "setup")
            {
                float prep = InteriorDesigner.Renovation.kMetricNaturalCookPointsAwardedPerNonCheapFoodPrepObject;
                float cook = InteriorDesigner.Renovation.kMetricNaturalCookPointsAwardedPerNonCheapCookingAppliance;
                if (prep == cook) throw new McpException("designercook_force: the two tunables are equal (" + prep + "), EA's slip changes nothing");
                GameObject pick = null;
                foreach (ICookingAppliance ca in Sims3.Gameplay.Queries.GetObjects<ICookingAppliance>())
                {
                    GameObject o = ca as GameObject;
                    if (o == null || o.HasBeenDestroyed || !o.InWorld || DcfCheap(o.GetType())) continue;
                    pick = o; break;
                }
                if (pick == null) throw new McpException("designercook_force: no non-cheap cooking appliance in the world");
                FieldInfo fActs = typeof(InteriorDesigner.Renovation).GetField("mActions", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (fActs == null) throw new McpException("designercook_force: Renovation.mActions not found");
                InteriorDesigner.Renovation r = Activator.CreateInstance(typeof(InteriorDesigner.Renovation), true) as InteriorDesigner.Renovation;
                if (r == null) throw new McpException("designercook_force: EA's Renovation constructor gave nothing");
                List<InteriorDesigner.Renovation.Action> acts = fActs.GetValue(r) as List<InteriorDesigner.Renovation.Action>;
                if (acts == null) { acts = new List<InteriorDesigner.Renovation.Action>(); fActs.SetValue(r, acts); }
                acts.Clear();
                acts.Add(new InteriorDesigner.Renovation.Action(pick, InteriorDesigner.Renovation.Origin.Bought, InteriorDesigner.Renovation.ActionType.Moved));
                float alsoPrep = pick is IFoodPrepObject && !DcfCheap(pick.GetType()) ? prep : 0f;  // EA's first call counts it too
                sDcfOff = alsoPrep + prep; sDcfOn = alsoPrep + cook;
                sDcfReno = r; sDcfBase = null; sDcfAfter = null;
                sDcfFacts = "one bought " + pick.GetType().Name + " (non-cheap cooking appliance), food-prep points " + prep + ", cooking-appliance points " + cook
                    + ", EA's score " + sDcfOff + ", intended " + sDcfOn;
                Dictionary<string, object> r0 = Util.Obj();
                r0["facts"] = sDcfFacts;
                return r0;
            }
            if (sDcfReno == null) throw new McpException("designercook_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = typeof(InteriorDesigner.Renovation).GetMethod("Metric_Trait_NaturalCook", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
                if (m == null) throw new McpException("designercook_force: Renovation.Metric_Trait_NaturalCook not found");
                DcfMetricFn fn = (DcfMetricFn)Delegate.CreateDelegate(typeof(DcfMetricFn), sDcfReno, m);  // bind-ok: Renovation.Metric_Trait_NaturalCook is a private concrete method
                sDcfBase = (int[])DcfCounters().Clone();
                sDcfGot = fn();
                sDcfAfter = (int[])DcfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["score"] = sDcfGot;
                return t;
            }
            if (op != "read") throw new McpException("designercook_force: op setup|trigger|read|undo");
            if (sDcfAfter == null) throw new McpException("designercook_force: run op trigger before read");
            int would = sDcfAfter[kDcfWould] - sDcfBase[kDcfWould], fixd = sDcfAfter[kDcfFixed] - sDcfBase[kDcfFixed], err = sDcfAfter[kDcfErr] - sDcfBase[kDcfErr];
            bool? on = ModOn("designercookmetric");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sDcfGot == sDcfOff ? "BROKEN" : fixd > 0 && would == 0 && sDcfGot == sDcfOn ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "designercookmetric force (switch " + (on == true ? "on" : "off") + "): " + sDcfFacts + ", score now " + sDcfGot
                + "; case seen and EA's code ran " + would + ", fix acted " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kDcfWould] = would; res["fixed_" + kDcfFixed] = fixd; res["errors_" + kDcfErr] = err;
            return res;
        }
    }
}
