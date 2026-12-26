using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // chasevoxname_force (docs/5603 forced repro): {op: "trigger"|"read"}.
    //   trigger: EA's ChaseMean definition makes a mean chase (IsMeanChase true) for a teen-or-older human of the active
    //            household on another Sim in the world; the instance is never queued. Its PlayVoxCallback (the route callback,
    //            hooked by chasevoxname) is called 30 times: each call is EA's coin flip, so about 15 pick the adult
    //            mean-chase line (P(none in 30) = 2^-30). Only voice lines play.
    //   read:    "chasevoxname force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //            BROKEN = the tab name was played (would up); FIXED = the real name (fixed up), no tab name.
    public static partial class Handlers
    {
        static void RegisterForceChaseVoxName() { Dispatcher.Register("chasevoxname_force", ForceChaseVoxName); }

        static int[] sCvnfBase, sCvnfAfter;
        static string sCvnfFacts;

        static object ForceChaseVoxName(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 47232) throw new McpException("ts3fixes counters missing or too short (need slot 47232)");
            if (op == "trigger")
            {
                Sim actor = null, target = null;
                if (Household.ActiveHousehold != null)
                    foreach (Sim s in Household.ActiveHousehold.Sims) if (s != null && s.SimDescription.IsHuman && s.SimDescription.TeenOrAbove) { actor = s; break; }
                if (actor == null) throw new McpException("chasevoxname_force: no teen-or-older human in the active household");
                foreach (Sim s in LotManager.Actors) if (s != null && s != actor && !s.HasBeenDestroyed && s.SimDescription.IsHuman) { target = s; break; }
                if (target == null) throw new McpException("chasevoxname_force: no second human Sim in the world");
                Sim.ChaseBaseClass chase = Sim.ChaseMean.Singleton.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) as Sim.ChaseBaseClass;
                if (chase == null || !chase.IsMeanChase) throw new McpException("chasevoxname_force: EA's ChaseMean definition made no mean chase");
                sCvnfBase = (int[])c.Clone();
                for (int i = 0; i < 30; i++) chase.PlayVoxCallback(null, null);
                sCvnfAfter = (int[])c.Clone();
                sCvnfFacts = "30 PlayVoxCallback calls of a mean chase by " + actor.FullName + " on " + target.FullName;
                Dictionary<string, object> r0 = Util.Obj();
                r0["line"] = "chasevoxname force trigger: " + sCvnfFacts;
                return r0;
            }
            if (op != "read") throw new McpException("chasevoxname_force: op trigger|read");
            if (sCvnfAfter == null) throw new McpException("chasevoxname_force: run op trigger first");
            int would = sCvnfAfter[47231] - sCvnfBase[47231], fix = sCvnfAfter[47230] - sCvnfBase[47230], err = sCvnfAfter[47232] - sCvnfBase[47232];
            bool? on = ModOn("chasevoxname");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 ? "BROKEN" : on == true && fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "chasevoxname force (switch " + (on == true ? "on" : "off") + "): " + sCvnfFacts
                + "; deltas would 47231=" + would + ", fixed 47230=" + fix + ", errors 47232=" + err + "; verdict: " + verdict;
            res["would"] = would; res["fixed"] = fix; res["errors"] = err; res["verdict"] = verdict;
            sCvnfAfter = null;
            return res;
        }
    }
}
