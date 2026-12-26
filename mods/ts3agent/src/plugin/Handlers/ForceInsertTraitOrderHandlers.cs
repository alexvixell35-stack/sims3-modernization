using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // inserttraitorder_force (repro inserttraitorder-force, docs/4403): EA's InteractionQueue.InsertInteraction assigns the
    // "trait behind the last decision" before the entry's Test, so a push that fails its Test still changes it.
    //   {op: "setup"}   actor = the active Sim (selectable); finds an NPC target and a social (ActionData.AllActions) whose
    //                   autonomous SocialInteractionA.Definition Test fails for this pair. Remembers the counters.
    //   {op: "trigger"} creates that social autonomously and calls EA's InteractionQueue.Add on the active Sim (Add ->
    //                   InsertInteraction -> Test fails, nothing is queued). Counters around this one call.
    //   {op: "read"}    line "inserttraitorder force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    //                   BROKEN = the insert failed and EA had assigned the trait (would up); FIXED = the assignment was held
    //                   and dropped (fixed up).
    //   {op: "undo"}    clears the remembered state (a failed push leaves the queue as it was).
    public static partial class Handlers
    {
        static void RegisterForceInsertTraitOrder() { Dispatcher.Register("inserttraitorder_force", ForceInsertTraitOrder); }

        static Sim sItfActor, sItfTarget;
        static string sItfKey;
        static int[] sItfBase, sItfAfter;
        static bool sItfAdded;
        static string sItfTraitBefore, sItfTraitAfter;
        const int kItfFixed = 40030, kItfHh = 40031, kItfErr = 40032, kItfWould = 40033;

        static int[] ItfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kItfWould) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool ItfFails(Sim actor, Sim target, string key)
        {
            try
            {
                InteractionObjectPair p = new InteractionObjectPair(new SocialInteractionA.Definition(key, new string[0], null, false, TraitNames.Unknown), target);
                InteractionInstanceParameters ip = new InteractionInstanceParameters(p, actor, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                GreyedOutTooltipCallback cb = null;
                return !IUtil.IsPass(p.InteractionDefinition.Test(ref ip, ref cb));
            }
            catch (Exception) { return false; }
        }

        static object ForceInsertTraitOrder(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sItfActor = Sim.ActiveActor; sItfTarget = null; sItfKey = null; sItfAfter = null;
                if (sItfActor == null || !sItfActor.IsSelectable) throw new McpException("inserttraitorder_force: no selectable active Sim");
                List<string> keys = new List<string>(ActionData.AllActions);
                foreach (Sim t in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (t == null || t == sItfActor || t.HasBeenDestroyed || !t.InWorld || t.SimDescription == null) continue;
                    foreach (string k in keys) if (ItfFails(sItfActor, t, k)) { sItfKey = k; break; }
                    if (sItfKey != null) { sItfTarget = t; break; }
                }
                if (sItfTarget == null) throw new McpException("inserttraitorder_force: no social fails its autonomous Test for the active Sim");
                sItfBase = (int[])ItfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["actor"] = sItfActor.FullName; r["target"] = sItfTarget.FullName; r["social"] = sItfKey;
                return r;
            }
            if (op == "undo") { sItfActor = sItfTarget = null; sItfAfter = null; Dictionary<string, object> u = Util.Obj(); u["undone"] = true; return u; }
            if (sItfTarget == null || sItfBase == null) throw new McpException("inserttraitorder_force: run op setup first");
            if (op == "trigger")
            {
                InteractionInstance ii = new SocialInteractionA.Definition(sItfKey, new string[0], null, false, TraitNames.Unknown)
                    .CreateInstance(sItfTarget, sItfActor, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                sItfTraitBefore = sItfActor.Autonomy.TraitToDisplay.ToString();
                sItfBase = (int[])ItfCounters().Clone();
                sItfAdded = sItfActor.InteractionQueue.Add(ii);
                sItfAfter = (int[])ItfCounters().Clone();
                sItfTraitAfter = sItfActor.Autonomy.TraitToDisplay.ToString();
                if (sItfAdded) { try { sItfActor.InteractionQueue.CancelInteraction(ii, false); } catch (Exception) { } }
                Dictionary<string, object> t = Util.Obj();
                t["added"] = sItfAdded; t["trait_before"] = sItfTraitBefore; t["trait_after"] = sItfTraitAfter;
                return t;
            }
            if (op != "read") throw new McpException("inserttraitorder_force: op setup|trigger|read|undo");
            if (sItfAfter == null) throw new McpException("inserttraitorder_force: run op trigger before read");
            int[] c = sItfAfter;
            int would = c[kItfWould] - sItfBase[kItfWould], fx = c[kItfFixed] - sItfBase[kItfFixed] + c[kItfHh] - sItfBase[kItfHh], err = c[kItfErr] - sItfBase[kItfErr];
            bool? on = ModOn("inserttraitorder");
            string verdict = err > 0 || sItfAdded ? "NOBUG" : would > 0 && fx == 0 ? "BROKEN" : fx > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "inserttraitorder force (switch " + (on == true ? "on" : "off") + "): " + sItfActor.FullName + " autonomous " + sItfKey + " on " + sItfTarget.FullName
                + ": queued " + sItfAdded + ", trait shown " + sItfTraitBefore + " -> " + sItfTraitAfter + "; assigned for a failed insert " + would
                + ", held and dropped " + fx + ", errors " + err + "; verdict: " + verdict;
            res["would_40033"] = would; res["fixed_40030_40031"] = fx; res["errors_40032"] = err;
            return res;
        }
    }
}
