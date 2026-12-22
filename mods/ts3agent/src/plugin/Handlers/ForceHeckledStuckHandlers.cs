using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // heckledstuck_force (repro heckledstuck-force, docs/2140): a Sim stays Heckled when the heckler's 10-minute reset alarm (owned
    // by the heckler's Sim object) is gone, as after the heckler despawns inside the cooldown.
    //   {op: "setup"}   picks two NPC Sims (not selectable, not in the active household): a target that is not Heckled and an actor.
    //                   Sets the target's Heckled with EA's setter and arms no reset: the state a lost heckler alarm leaves.
    //   {op: "trigger"} EA's own Sim+Heckle+Definition.Test (actor, target). The fix runs at its start; EA's body only reads.
    //   {op: "read"}    line "heckledstuck force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" from the trigger's counter deltas
    //                   and the target's flag after it. BROKEN = stale flag seen and kept; FIXED = cleared.
    //   {op: "undo"}    clears the flag if setup set it and it is still set.
    public static partial class Handlers
    {
        static void RegisterForceHeckledStuck() { Dispatcher.Register("heckledstuck_force", ForceHeckledStuck); }

        static Sim sHkfTarget, sHkfActor;
        static bool sHkfSet;
        static int[] sHkfBase, sHkfAfter;
        static string sHkfTest = "";
        const int kHkfFixed = 28628, kHkfWould = 28629, kHkfErr = 28630;

        static int[] HkfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kHkfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        delegate bool HkfTestFn(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback cb);
        static object ForceHeckledStuck(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                HkfUndo();
                Sim target = null, actor = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                        || !s.SimDescription.TeenOrAbove || s.Heckled) continue;
                    if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                    if (target == null) target = s; else { actor = s; break; }
                }
                if (target == null || actor == null) throw new McpException("heckledstuck_force: need two NPC Sims in the world");
                sHkfTarget = target; sHkfActor = actor;
                target.Heckled = true;
                sHkfSet = true;
                sHkfBase = (int[])HkfCounters().Clone();
                sHkfAfter = null; sHkfTest = "";
                Dictionary<string, object> r = Util.Obj();
                r["target"] = target.FullName; r["actor"] = actor.FullName;
                return r;
            }
            if (op == "undo") { bool had = sHkfSet; HkfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sHkfTarget == null || sHkfBase == null) throw new McpException("heckledstuck_force: run op setup first");
            if (op == "trigger")
            {
                Type def = typeof(Sim.Heckle).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
                MethodInfo test = def == null ? null : def.GetMethod("Test", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
                if (test == null) throw new McpException("heckledstuck_force: Sim+Heckle+Definition.Test not found");
                sHkfBase = (int[])HkfCounters().Clone(); // deltas of this one synchronous call only
                try
                {
                    GreyedOutTooltipCallback cb = null;
                    HkfTestFn fn = (HkfTestFn)Delegate.CreateDelegate(typeof(HkfTestFn), Sim.Heckle.Singleton, test);  // bind-ok: the hooked EA method; MethodInfo.Invoke on a swapped body throws TargetException
                    sHkfTest = "Test returned " + fn(sHkfActor, sHkfTarget, false, ref cb);
                }
                catch (Exception e) { sHkfTest = "Test threw " + e.GetType().Name; }
                sHkfAfter = (int[])HkfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["test"] = sHkfTest;
                return t;
            }
            if (op != "read") throw new McpException("heckledstuck_force: op setup|trigger|read|undo");
            if (sHkfAfter == null) throw new McpException("heckledstuck_force: run op trigger before read");
            int[] c = sHkfAfter;
            int would = c[kHkfWould] - sHkfBase[kHkfWould], fixd = c[kHkfFixed] - sHkfBase[kHkfFixed], err = c[kHkfErr] - sHkfBase[kHkfErr];
            bool heckled = sHkfTarget.Heckled;
            bool? on = ModOn("heckledstuck");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && heckled ? "BROKEN" : fixd > 0 && would == 0 && !heckled ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "heckledstuck force (switch " + (on == true ? "on" : "off") + "): " + sHkfTarget.FullName + " by " + sHkfActor.FullName + ", " + sHkfTest
                + "; Heckled after: " + (heckled ? "kept" : "cleared") + "; stale kept " + would + ", cleared " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_28629"] = would; res["fixed_28628"] = fixd; res["errors_28630"] = err;
            return res;
        }

        static void HkfUndo()
        {
            if (sHkfSet && sHkfTarget != null && !sHkfTarget.HasBeenDestroyed && sHkfTarget.Heckled) sHkfTarget.Heckled = false;
            sHkfSet = false;
        }
    }
}
