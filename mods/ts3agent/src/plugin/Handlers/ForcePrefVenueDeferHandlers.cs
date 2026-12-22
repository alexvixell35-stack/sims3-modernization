using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;

namespace Ts3Agent
{
    // prefvenuedefer_force (repro prefvenuedefer-force, docs/3408). Calls MetaAutonomyManager.UpdatePreferredVenuesForSim
    // five times in a row for the active Sim (what one Sim set-up does: one call per trait or skill added), in one frame.
    // The Sim's own list is rebuilt by those calls; nothing else changes.
    //   Line "prefvenuedefer force (switch off|on): calls 5, venues N; would .., fixed .., errors ..; verdict: ...".
    //   BROKEN = would 34080 +4 (EA's 5 full walks); FIXED = fixed 34081 +4 (one now, one rebuild on the next step).
    public static partial class Handlers
    {
        static void RegisterForcePrefVenueDefer() { Dispatcher.Register("prefvenuedefer_force", ForcePrefVenueDefer); }

        static int[] PvdCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 34083) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return (int[])c.Clone();
        }

        static object ForcePrefVenueDefer(Args a)
        {
            RequireLive();
            Sim sim = Sim.ActiveActor;
            if (sim == null || sim.Autonomy == null) throw new McpException("prefvenuedefer_force: no active Sim with autonomy");
            int[] before = PvdCounters();
            for (int i = 0; i < 5; i++) MetaAutonomyManager.UpdatePreferredVenuesForSim(sim);
            int[] aft = PvdCounters();
            int would = aft[34080] - before[34080], fixedN = aft[34081] - before[34081], err = aft[34082] - before[34082];
            bool? on = ModOn("prefvenuedefer");
            string verdict = err > 0 ? "NOBUG" : would == 4 && fixedN == 0 ? "BROKEN" : fixedN == 4 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "prefvenuedefer force (switch " + (on == true ? "on" : "off") + "): calls 5, venues " + sim.Autonomy.PreferredVenues.Count
                + "; would " + would + ", fixed " + fixedN + ", errors " + err + "; verdict: " + verdict;
            res["would_34080"] = would; res["fixed_34081"] = fixedN; res["errors_34082"] = err;
            return res;
        }
    }
}
