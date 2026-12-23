using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // highchairbowl_force (repro highchairbowl-force, docs/4103): the high chair's bowl cleanup throws when the chair's reset already
    // nulled the bowl, and the feeding interactions find "bowl already there" only after the walk.
    //   {op: "setup"}   picks a HighChair in the world (the repro buys one) and a Sim (a toddler if there is one). The chair must be
    //                   empty (no toddler, no bowl, no bottle). Remembers the counters.
    //   {op: "trigger"} case null: EA's ToddlerEatFood.DestroyBowlCallback on an instance for that chair with FoodBowl null (the
    //                   state HighChairBase.DoReset leaves before the toddler's queue reset runs the interaction's Cleanup), through
    //                   reflection; EA throws NullReferenceException. case first (only with highchairbowlfirst on, since EA's Run
    //                   would route from here): FoodBowl set to a bowl out of world, GiveBabyFood.Run on a fresh instance must return
    //                   false at once. The bowl is destroyed and FoodBowl reset to null afterwards.
    //   {op: "read"}    line "highchairbowl force (bowl on|off, first on|off): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = the callback threw and would 38233 rose; FIXED = no throw, fixed null 38230 and fixed first 38232 rose.
    public static partial class Handlers
    {
        delegate void HcfVoidFn(); delegate bool HcfRunFn();
        static void RegisterForceHighChairBowl() { Dispatcher.Register("highchairbowl_force", ForceHighChairBowl); }

        const BindingFlags kHcfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static HighChair sHcfChair;
        static Sim sHcfSim;
        static int[] sHcfBase, sHcfAfter;
        static string sHcfNull = "", sHcfFirst = "";
        const int kHcfNull = 38230, kHcfOrphan = 38231, kHcfFirst = 38232, kHcfWould = 38233, kHcfWouldFirst = 38234, kHcfErr = 38235;

        static int[] HcfCounters1525()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kHcfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static InteractionInstance HcfInstance(string nested, Sim actor)
        {
            Type t = typeof(HighChairBase).GetNestedType(nested, kHcfAll);
            FieldInfo f = t != null ? t.GetField("Singleton", kHcfAll) : null;
            InteractionDefinition d = f != null ? f.GetValue(null) as InteractionDefinition : null;
            if (d == null) throw new McpException("highchairbowl_force: HighChairBase+" + nested + ".Singleton not found");
            return d.CreateInstance(sHcfChair, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, false);
        }

        static object ForceHighChairBowl(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                HighChair chair = null;
                foreach (HighChair h in Sims3.Gameplay.Queries.GetObjects<HighChair>())
                    if (h != null && !h.HasBeenDestroyed && h.InWorld && h.Toddler == null && h.FoodBowl == null && h.BabyBottle == null) { chair = h; break; }
                if (chair == null) throw new McpException("highchairbowl_force: no empty HighChair in the world (buy one first)");
                Sim sim = null, spare = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null) continue;
                    if (s.SimDescription.IsHuman && s.SimDescription.Toddler) { sim = s; break; }
                    if (spare == null && s.SimDescription.IsHuman) spare = s;
                }
                sHcfChair = chair; sHcfSim = sim ?? spare;
                if (sHcfSim == null) throw new McpException("highchairbowl_force: no human Sim in the world");
                sHcfBase = (int[])HcfCounters1525().Clone(); sHcfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["chair"] = chair.ObjectId.Value; r["sim"] = sHcfSim.FullName; r["sim_toddler"] = sHcfSim.SimDescription.Toddler;
                return r;
            }
            if (sHcfChair == null || sHcfBase == null) throw new McpException("highchairbowl_force: run op setup first");
            if (op == "trigger")
            {
                sHcfBase = (int[])HcfCounters1525().Clone();
                Bowl bowl = null;
                try
                {
                    sHcfChair.FoodBowl = null;
                    InteractionInstance eat = HcfInstance("ToddlerEatFood", sHcfSim);
                    MethodInfo cb = eat.GetType().GetMethod("DestroyBowlCallback", kHcfAll);
                    if (cb == null) throw new McpException("highchairbowl_force: ToddlerEatFood.DestroyBowlCallback not found");
                    try { ((HcfVoidFn)Delegate.CreateDelegate(typeof(HcfVoidFn), eat, cb))(); sHcfNull = "no throw"; }  // bind-ok: EA's concrete DestroyBowlCallback (hooked: Invoke threw TargetException in the 12-22 load)
                    catch (Exception e) { if (e is Sims3.SimIFace.ResetException) throw; sHcfNull = e.GetType().Name; }
                    if (ModOn("highchairbowlfirst") == true)
                    {
                        bowl = GlobalFunctions.CreateObjectOutOfWorld("Bowl") as Bowl;
                        if (bowl == null) throw new McpException("highchairbowl_force: no Bowl object");
                        sHcfChair.FoodBowl = bowl;
                        InteractionInstance give = HcfInstance("GiveBabyFood", sHcfSim);
                        MethodInfo run = give.GetType().GetMethod("Run", kHcfAll, null, Type.EmptyTypes, null);
                        object ok = ((HcfRunFn)Delegate.CreateDelegate(typeof(HcfRunFn), give, run))();  // bind-ok: EA's concrete Run
                        sHcfFirst = "Run returned " + ok;
                    }
                    else sHcfFirst = "skipped (first off: EA's Run would route)";
                }
                finally
                {
                    sHcfAfter = (int[])HcfCounters1525().Clone();
                    sHcfChair.FoodBowl = null;
                    if (bowl != null && !bowl.HasBeenDestroyed) bowl.Destroy();
                }
                Dictionary<string, object> t = Util.Obj();
                t["null_case"] = sHcfNull; t["first_case"] = sHcfFirst;
                return t;
            }
            if (op != "read") throw new McpException("highchairbowl_force: op setup|trigger|read");
            if (sHcfAfter == null) throw new McpException("highchairbowl_force: run op trigger before read");
            int[] c = sHcfAfter, b = sHcfBase;
            int w = c[kHcfWould] - b[kHcfWould], wf = c[kHcfWouldFirst] - b[kHcfWouldFirst], fn = c[kHcfNull] - b[kHcfNull];
            int fo = c[kHcfOrphan] - b[kHcfOrphan], ff = c[kHcfFirst] - b[kHcfFirst], err = c[kHcfErr] - b[kHcfErr];
            bool? on = ModOn("highchairbowl"), first = ModOn("highchairbowlfirst");
            bool broken = sHcfNull == "NullReferenceException" && w >= 1 && fn + ff == 0;
            bool fixd = sHcfNull == "no throw" && fn >= 1 && ff >= 1 && sHcfFirst == "Run returned False" && w + wf == 0;
            string verdict = err > 0 ? "NOBUG" : broken ? "BROKEN" : fixd ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "highchairbowl force (bowl " + (on == true ? "on" : "off") + ", first " + (first == true ? "on" : "off") + "): "
                + sHcfSim.FullName + "; null bowl callback: " + sHcfNull + "; bowl already there: " + sHcfFirst + "; would bowl " + w
                + ", would first " + wf + ", fixed null " + fn + ", fixed orphan " + fo + ", fixed first " + ff + ", errors " + err + "; verdict: " + verdict;
            res["would_bowl_38233"] = w; res["would_first_38234"] = wf; res["fixed_null_38230"] = fn; res["fixed_orphan_38231"] = fo;
            res["fixed_first_38232"] = ff; res["errors_38235"] = err;
            return res;
        }
    }
}
