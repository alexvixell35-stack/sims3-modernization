using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // traitlearnempty_force (repro traitlearnempty-force, docs/2033): Relationship.ConsiderLearningAboutTargetSim enters its
    // target-trait arm whenever LHS.TargetTraits is not null, so a rule with an empty list learns nothing and never reaches
    // EA's random-trait arm.
    //   {op: "setup"}   the active Sim, an NPC human target, and a shipped social rule (SocialRuleLHS dictionary) whose
    //                   target-trait list is empty, Partner not True, a matching RHS with LearnRandomTrait, no mood notice.
    //   {op: "trigger"} takes the counters, calls EA's ConsiderLearningAboutTargetSim(active, target, rule) once, takes them again.
    //   {op: "read"}    line "traitlearnempty force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's counter deltas.
    //                   BROKEN = the empty list was seen and EA's arm ran (would up, fixed 0); FIXED = the list was hidden
    //                   for EA's call (fixed up, would 0). The active Sim is a household Sim: the on arm sets traitlearnemptyhh.
    //   {op: "undo"}    nothing to undo (kept for the repro shape).
    public static partial class Handlers
    {
        const int kTleWould = 22720, kTleFixed = 22721, kTleErr = 22722;
        static Sim sTleSim, sTleTarget;
        static SocialRule sTleRule;
        static string sTleKey, sTleFacts;
        static int[] sTleBase, sTleAfter;

        static void RegisterForceTraitLearnEmpty() { Dispatcher.Register("traitlearnempty_force", ForceTraitLearnEmpty); }

        static int[] TleCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kTleErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without Leftovers.cs counters)");
            return c;
        }

        static object ForceTraitLearnEmpty(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { Dictionary<string, object> u = Util.Obj(); u["undone"] = false; return u; }
            if (op == "setup")
            {
                sTleSim = Sim.ActiveActor;
                if (sTleSim == null || sTleSim.HasBeenDestroyed || !sTleSim.IsActiveSim) throw new McpException("traitlearnempty_force: no active Sim");
                sTleTarget = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman
                        && s.TraitManager != null && (s.Household == null || s.Household != Household.ActiveHousehold)) { sTleTarget = s; break; }
                if (sTleTarget == null) throw new McpException("traitlearnempty_force: no NPC human in the world");
                FieldInfo dictF = typeof(SocialRuleLHS).GetField("sDictionary", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
                Dictionary<string, List<SocialRuleLHS>> dict = dictF == null ? null : dictF.GetValue(null) as Dictionary<string, List<SocialRuleLHS>>;
                if (dict == null) throw new McpException("traitlearnempty_force: SocialRuleLHS.sDictionary not found");
                sTleRule = null; sTleKey = null;
                foreach (KeyValuePair<string, List<SocialRuleLHS>> kv in dict)
                {
                    if (kv.Value == null) continue;
                    foreach (SocialRuleLHS lhs in kv.Value)
                    {
                        if (lhs == null || lhs.Partner == MaybeBool.True || lhs.TargetTraits == null || lhs.TargetTraits.Count != 0) continue;
                        if (lhs.TargetMood != -101 && lhs.TargetMood < 0) continue;  // EA would show a mood notice
                        SocialRule r = new SocialRule(kv.Key, lhs);
                        if (r.RHS == null || !r.RHS.LearnRandomTrait) continue;
                        sTleRule = r; sTleKey = kv.Key;
                        break;
                    }
                    if (sTleRule != null) break;
                }
                if (sTleRule == null) throw new McpException("traitlearnempty_force: no shipped rule with an empty target-trait list and LearnRandomTrait");
                sTleBase = null; sTleAfter = null; sTleFacts = null;
                Dictionary<string, object> r0 = Util.Obj();
                r0["sim"] = sTleSim.FullName; r0["target"] = sTleTarget.FullName; r0["rule"] = sTleKey;
                return r0;
            }
            if (sTleRule == null || sTleSim == null || sTleTarget == null || sTleTarget.HasBeenDestroyed) throw new McpException("traitlearnempty_force: run op setup first");
            if (op == "trigger")
            {
                if (!sTleSim.IsActiveSim) throw new McpException("traitlearnempty_force: the setup Sim is no longer the active Sim");
                Relationship rel = Relationship.Get(sTleSim, sTleTarget, true);
                sTleBase = (int[])TleCounters().Clone();
                rel.ConsiderLearningAboutTargetSim(sTleSim, sTleTarget, sTleRule);
                sTleAfter = (int[])TleCounters().Clone();
                sTleFacts = "rule " + sTleKey + " (empty target-trait list, LearnRandomTrait), list after the call " + (sTleRule.LHS.TargetTraits == null ? "null" : "kept");
                Dictionary<string, object> t = Util.Obj();
                t["facts"] = sTleFacts;
                return t;
            }
            if (op != "read") throw new McpException("traitlearnempty_force: op setup|trigger|read|undo");
            if (sTleAfter == null) throw new McpException("traitlearnempty_force: run op trigger before read");
            int would = sTleAfter[kTleWould] - sTleBase[kTleWould], fixd = sTleAfter[kTleFixed] - sTleBase[kTleFixed], err = sTleAfter[kTleErr] - sTleBase[kTleErr];
            bool? on = ModOn("traitlearnempty");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "traitlearnempty force (switch " + (on == true ? "on" : "off") + "): " + sTleSim.FullName + " / " + sTleTarget.FullName + ", " + sTleFacts
                + "; case seen and EA's code ran " + would + ", fix acted " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kTleWould] = would; res["fixed_" + kTleFixed] = fixd; res["errors_" + kTleErr] = err;
            return res;
        }
    }
}
