using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.CAS;

namespace Ts3Agent
{
    // vhomebedtime_force (repro vhomebedtime-force, docs/4302): EA's GoToVirtualHomeMeta score gives the late-night go-home
    // push only to playable ghosts, so virtual-home townies never get it at bedtime.
    //   {op: "setup"}   picks an NPC Sim with a virtual home (not selectable, not in the active household, not a playable
    //                   ghost) for whom IsTimeForBed is true (the repro sets the clock to 02:00 first). Remembers the counters.
    //   {op: "trigger"} EA's own GoToVirtualHomeMeta.Definition.CalculateScore (the meta score autonomy calls) for that Sim,
    //                   counters taken right around the one synchronous call.
    //   {op: "read"}    line "vhomebedtime force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's counter deltas.
    public static partial class Handlers
    {
        static void RegisterForceVhomeBedtime() { Dispatcher.Register("vhomebedtime_force", ForceVhomeBedtime); }

        static Sim sVhfSim;
        static int[] sVhfBase, sVhfAfter;
        static float sVhfScore = float.NaN;

        static int[] VhfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 39422) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceVhomeBedtime(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim pick = null, spare = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.Autonomy == null || s.SimDescription == null) continue;
                    if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                    if (s.VirtualLotHome == null || s.SimDescription.IsPlayableGhost) continue;
                    if (s.IsTimeForBed) { pick = s; break; }
                    if (spare == null) spare = s;
                }
                Dictionary<string, object> r = Util.Obj();
                if (pick == null) { r["case"] = false; r["line"] = "vhomebedtime force: no virtual-home NPC for whom it is bedtime" + (spare == null ? " (none with a virtual home)" : "") + ": NOCASE"; return r; }
                sVhfSim = pick; sVhfAfter = null; sVhfScore = float.NaN;
                sVhfBase = (int[])VhfCounters().Clone();
                r["case"] = true; r["sim"] = pick.FullName;
                return r;
            }
            if (sVhfSim == null || sVhfBase == null) throw new McpException("vhomebedtime_force: run op setup first");
            if (op == "trigger")
            {
                Sim.GoToVirtualHomeMeta.Definition d = (Sim.GoToVirtualHomeMeta.Definition)Sim.GoToVirtualHomeMeta.Singleton;
                InteractionObjectPair iop = new InteractionObjectPair(d, sVhfSim.VirtualLotHome);
                sVhfBase = (int[])VhfCounters().Clone();
                sVhfScore = d.CalculateScore(iop, sVhfSim.Autonomy);
                sVhfAfter = (int[])VhfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["score"] = sVhfScore;
                return t;
            }
            if (op != "read") throw new McpException("vhomebedtime_force: op setup|trigger|read");
            if (sVhfAfter == null) throw new McpException("vhomebedtime_force: run op trigger before read");
            int would = sVhfAfter[39421] - sVhfBase[39421], fixedN = sVhfAfter[39420] - sVhfBase[39420], err = sVhfAfter[39422] - sVhfBase[39422];
            bool? on = ModOn("vhomebedtime");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixedN == 0 ? "BROKEN" : fixedN > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> o = Util.Obj();
            o["line"] = "vhomebedtime force (switch " + (on == true ? "on" : "off") + "): " + sVhfSim.FullName + " (virtual home, bedtime), meta go-home score "
                + sVhfScore + "; would " + would + ", fixed " + fixedN + ", errors " + err + "; verdict: " + verdict;
            o["would_39421"] = would; o["fixed_39420"] = fixedN; o["errors_39422"] = err;
            return o;
        }
    }
}
