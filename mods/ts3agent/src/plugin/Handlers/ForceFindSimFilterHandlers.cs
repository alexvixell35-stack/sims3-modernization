using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // findsimfilter_force (repro findsimfilter-force, docs/3508): EA's FindSimOfRelationshipType filters with a remove-and-restart
    // walk (O(k * n)).
    //   {op: "setup"}   the active Sim; EA's FindAllSimsOfRelationshipType(AcquaintanceOrHigher) and the set left after EA's
    //                   reject test (pets, ghosts, service mummies, gender, home world), kept
    //   {op: "trigger"} 30 calls of EA's FindSimOfRelationshipType(AcquaintanceOrHigher, null, Undefined, null, GenderMask, true),
    //                   timed; each answer must be null only when the set is empty, else one of the set
    //   {op: "read"}    line "findsimfilter force (switch off|on): calls 30, ms <n>, candidates <n>/<n>, answers ok <bool>; would ..,
    //                   fast .., removed .., errors ..; verdict: BROKEN|FIXED|NOBUG". BROKEN = would +30 (EA's walk); FIXED =
    //                   fast +30 and every answer in EA's set.
    //   {op: "undo"}    nothing to put back (read-only on game state).
    public static partial class Handlers
    {
        static void RegisterForceFindSimFilter() { Dispatcher.Register("findsimfilter_force", ForceFindSimFilter); }

        const int kFsfW = 34664, kFsfF = 34665, kFsfR = 34666, kFsfE = 34667, kFsfCalls = 30;
        static Sim sFsfSim;
        static List<Sim> sFsfSet;
        static int sFsfAll, sFsfMs;
        static bool sFsfOk, sFsfTrig;
        static int[] sFsfBase;

        static int[] FsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFsfE) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceFindSimFilter(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sFsfSim != null; sFsfSim = null; sFsfSet = null; sFsfTrig = false; sFsfBase = null; Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                Sim sim = Sim.ActiveActor;
                if (sim == null || sim.SocialComponent == null) throw new McpException("findsimfilter_force: no active Sim");
                List<Sim> all = sim.SocialComponent.FindAllSimsOfRelationshipType(OpportunityRelationshipTypes.AcquaintanceOrHigher, null, LongTermRelationshipTypes.Undefined, null);
                sFsfAll = all.Count;
                WorldName world = GameUtils.GetCurrentWorld();
                sFsfSet = new List<Sim>();
                foreach (Sim s in all)
                {
                    SimDescription d = s.SimDescription;
                    if (s.IsPet || (d.IsGhost && !d.IsPlayableGhost) || (d.IsMummy && d.IsServicePerson) || d.HomeWorld != world) continue;
                    sFsfSet.Add(s);
                }
                sFsfSim = sim; sFsfTrig = false; sFsfBase = (int[])FsfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sim.FullName; r["all"] = sFsfAll; r["kept"] = sFsfSet.Count;
                return r;
            }
            if (sFsfSim == null) throw new McpException("findsimfilter_force: run op setup first");
            if (op == "trigger")
            {
                sFsfOk = true;
                int t0 = System.Environment.TickCount;
                for (int i = 0; i < kFsfCalls; i++)
                {
                    Sim got = sFsfSim.SocialComponent.FindSimOfRelationshipType(OpportunityRelationshipTypes.AcquaintanceOrHigher, null, LongTermRelationshipTypes.Undefined, null, CASAgeGenderFlags.GenderMask, true);
                    if (got == null ? sFsfSet.Count != 0 : !sFsfSet.Contains(got)) sFsfOk = false;
                }
                sFsfMs = System.Environment.TickCount - t0;
                sFsfTrig = true;
                Dictionary<string, object> t = Util.Obj();
                t["ms"] = sFsfMs; t["ok"] = sFsfOk;
                return t;
            }
            if (op != "read") throw new McpException("findsimfilter_force: op setup|trigger|read|undo");
            if (!sFsfTrig) throw new McpException("findsimfilter_force: run op trigger before read");
            int[] k = FsfCounters();
            int w = k[kFsfW] - sFsfBase[kFsfW], f = k[kFsfF] - sFsfBase[kFsfF], rm = k[kFsfR] - sFsfBase[kFsfR], e = k[kFsfE] - sFsfBase[kFsfE];
            bool? on = ModOn("findsimfilter");
            string verdict = e > 0 || !sFsfOk ? "NOBUG" : w >= kFsfCalls && f == 0 ? "BROKEN" : f >= kFsfCalls && w == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "findsimfilter force (switch " + (on == true ? "on" : "off") + "): calls " + kFsfCalls + ", ms " + sFsfMs + ", candidates " + sFsfSet.Count + "/" + sFsfAll
                + ", answers ok " + sFsfOk + "; would " + w + ", fast " + f + ", removed " + rm + ", errors " + e + "; verdict: " + verdict;
            res["would_34664"] = w; res["fast_34665"] = f; res["removed_34666"] = rm; res["errors_34667"] = e;
            return res;
        }
    }
}
