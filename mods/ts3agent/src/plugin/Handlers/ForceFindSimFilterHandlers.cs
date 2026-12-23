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

        const int kFsfzW = 34664, kFsfzF = 34665, kFsfzR = 34666, kFsfzE = 34667, kFsfzCalls = 30;
        static Sim sFsfzSim;
        static List<Sim> sFsfzSet;
        static int sFsfzAll, sFsfzMs;
        static bool sFsfzOk, sFsfzTrig;
        static int[] sFsfzBase;

        static int[] FsfzCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFsfzE) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceFindSimFilter(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sFsfzSim != null; sFsfzSim = null; sFsfzSet = null; sFsfzTrig = false; sFsfzBase = null; Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                Sim sim = Sim.ActiveActor;
                if (sim == null || sim.SocialComponent == null) throw new McpException("findsimfilter_force: no active Sim");
                List<Sim> all = sim.SocialComponent.FindAllSimsOfRelationshipType(OpportunityRelationshipTypes.AcquaintanceOrHigher, null, LongTermRelationshipTypes.Undefined, null);
                sFsfzAll = all.Count;
                WorldName world = GameUtils.GetCurrentWorld();
                sFsfzSet = new List<Sim>();
                foreach (Sim s in all)
                {
                    SimDescription d = s.SimDescription;
                    if (s.IsPet || (d.IsGhost && !d.IsPlayableGhost) || (d.IsMummy && d.IsServicePerson) || d.HomeWorld != world) continue;
                    sFsfzSet.Add(s);
                }
                sFsfzSim = sim; sFsfzTrig = false; sFsfzBase = (int[])FsfzCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sim.FullName; r["all"] = sFsfzAll; r["kept"] = sFsfzSet.Count;
                return r;
            }
            if (sFsfzSim == null) throw new McpException("findsimfilter_force: run op setup first");
            if (op == "trigger")
            {
                sFsfzOk = true;
                int t0 = System.Environment.TickCount;
                for (int i = 0; i < kFsfzCalls; i++)
                {
                    Sim got = sFsfzSim.SocialComponent.FindSimOfRelationshipType(OpportunityRelationshipTypes.AcquaintanceOrHigher, null, LongTermRelationshipTypes.Undefined, null, CASAgeGenderFlags.GenderMask, true);
                    if (got == null ? sFsfzSet.Count != 0 : !sFsfzSet.Contains(got)) sFsfzOk = false;
                }
                sFsfzMs = System.Environment.TickCount - t0;
                sFsfzTrig = true;
                Dictionary<string, object> t = Util.Obj();
                t["ms"] = sFsfzMs; t["ok"] = sFsfzOk;
                return t;
            }
            if (op != "read") throw new McpException("findsimfilter_force: op setup|trigger|read|undo");
            if (!sFsfzTrig) throw new McpException("findsimfilter_force: run op trigger before read");
            int[] k = FsfzCounters();
            int w = k[kFsfzW] - sFsfzBase[kFsfzW], f = k[kFsfzF] - sFsfzBase[kFsfzF], rm = k[kFsfzR] - sFsfzBase[kFsfzR], e = k[kFsfzE] - sFsfzBase[kFsfzE];
            bool? on = ModOn("findsimfilter");
            string verdict = e > 0 || !sFsfzOk ? "NOBUG" : w >= kFsfzCalls && f == 0 ? "BROKEN" : f >= kFsfzCalls && w == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "findsimfilter force (switch " + (on == true ? "on" : "off") + "): calls " + kFsfzCalls + ", ms " + sFsfzMs + ", candidates " + sFsfzSet.Count + "/" + sFsfzAll
                + ", answers ok " + sFsfzOk + "; would " + w + ", fast " + f + ", removed " + rm + ", errors " + e + "; verdict: " + verdict;
            res["would_34664"] = w; res["fast_34665"] = f; res["removed_34666"] = rm; res["errors_34667"] = e;
            return res;
        }
    }
}
