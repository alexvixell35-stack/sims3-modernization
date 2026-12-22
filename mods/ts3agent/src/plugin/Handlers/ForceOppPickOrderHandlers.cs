using System;
using System.Collections.Generic;

using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Opportunities;

namespace Ts3Agent
{
    // opppickorder_force (repro opppickorder-force, docs/3507): EA's GetRandomOpportunityForSim runs IsAvailable on every entry of
    // the table before the cheap filters.
    //   {op: "setup"}   the active Sim; builds the phone candidate list both ways from the Skill table (EA's order: IsAvailable
    //                   first; cheap filters first) and keeps whether they match
    //   {op: "trigger"} 50 phone picks with EA's GetRandomOpportunityForSim(active Sim, Phone), timed
    //   {op: "read"}    line "opppickorder force (switch off|on): picks 50, ms <n>, same candidates <bool> (<n>); would .., fast ..,
    //                   skipped .., errors ..; verdict: BROKEN|FIXED|NOBUG". BROKEN = would +50 (EA's order); FIXED = fast +50,
    //                   skipped up, same candidates.
    //   {op: "undo"}    nothing to put back (read-only on game state).
    public static partial class Handlers
    {
        static void RegisterForceOppPickOrder() { Dispatcher.Register("opppickorder_force", ForceOppPickOrder); }

        const int kOpoW = 34656, kOpoF = 34657, kOpoS = 34658, kOpoE = 34659, kOpoPicks = 50;
        static Sim sOpoSim;
        static bool sOpoSame, sOpoTrig;
        static int sOpoCands;
        static long sOpoMs;
        static int[] sOpoBase;

        static int[] OpoCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kOpoE) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceOppPickOrder(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sOpoSim != null; sOpoSim = null; sOpoTrig = false; sOpoBase = null; Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                Sim sim = Sim.ActiveActor;
                if (sim == null || sim.SimDescription == null || sim.SimDescription.OpportunityHistory == null) throw new McpException("opppickorder_force: no active Sim");
                FieldInfo f = typeof(OpportunityManager).GetField("sSkillOpportunityList", BindingFlags.Static | BindingFlags.NonPublic);
                Dictionary<OpportunityNames, Opportunity> d = f == null ? null : f.GetValue(null) as Dictionary<OpportunityNames, Opportunity>;
                if (d == null) throw new McpException("opppickorder_force: Skill opportunity table not found");
                List<OpportunityNames> ea = new List<OpportunityNames>(), cheap = new List<OpportunityNames>();
                foreach (Opportunity o in d.Values)
                    if (o.IsAvailable(sim) && (o.SharedData.mOpportunityAvailability & OpportunityAvailability.Phone) != 0 && o.ChanceToGetOnPhone > 0f) ea.Add(o.Guid);
                foreach (Opportunity o in d.Values)
                    if ((o.SharedData.mOpportunityAvailability & OpportunityAvailability.Phone) != 0 && o.ChanceToGetOnPhone > 0f && o.IsAvailable(sim)) cheap.Add(o.Guid);
                sOpoSame = ea.Count == cheap.Count;
                for (int i = 0; sOpoSame && i < ea.Count; i++) sOpoSame = ea[i] == cheap[i];
                sOpoCands = ea.Count; sOpoSim = sim; sOpoTrig = false; sOpoBase = (int[])OpoCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sim.FullName; r["candidates"] = sOpoCands; r["same"] = sOpoSame;
                return r;
            }
            if (sOpoSim == null) throw new McpException("opppickorder_force: run op setup first");
            if (op == "trigger")
            {
                int t0 = Environment.TickCount;
                for (int i = 0; i < kOpoPicks; i++) OpportunityManager.GetRandomOpportunityForSim(sOpoSim, OpportunityAvailability.Phone);
                sOpoMs = Environment.TickCount - t0;
                sOpoTrig = true;
                Dictionary<string, object> t = Util.Obj();
                t["ms"] = sOpoMs;
                return t;
            }
            if (op != "read") throw new McpException("opppickorder_force: op setup|trigger|read|undo");
            if (!sOpoTrig) throw new McpException("opppickorder_force: run op trigger before read");
            int[] k = OpoCounters();
            int w = k[kOpoW] - sOpoBase[kOpoW], fa = k[kOpoF] - sOpoBase[kOpoF], sk = k[kOpoS] - sOpoBase[kOpoS], e = k[kOpoE] - sOpoBase[kOpoE];
            bool? on = ModOn("opppickorder");
            string verdict = e > 0 || !sOpoSame ? "NOBUG" : w >= kOpoPicks && fa == 0 ? "BROKEN" : fa >= kOpoPicks && sk >= 1 && w == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "opppickorder force (switch " + (on == true ? "on" : "off") + "): picks " + kOpoPicks + ", ms " + sOpoMs + ", same candidates " + sOpoSame + " (" + sOpoCands
                + "); would " + w + ", fast " + fa + ", skipped " + sk + ", errors " + e + "; verdict: " + verdict;
            res["would_34656"] = w; res["fast_34657"] = fa; res["skipped_34658"] = sk; res["errors_34659"] = e;
            return res;
        }
    }
}
