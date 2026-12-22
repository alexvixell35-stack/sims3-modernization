using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interfaces;

namespace Ts3Agent
{
    // prefvenue_force (repro prefvenuerefresh-force, docs/3407). Empties the active Sim's preferred venues (the stale list a
    // scuba level-up or a household switch leaves), runs ts3fixes' after-step of those swaps (Fixes.PvrAfter, EA's
    // UpdatePreferredVenuesForSim) and counts the venues, then puts the Sim's own list back.
    //   Line "prefvenuerefresh force (switch off|on): venues before N, emptied 0, after M; would .., fixed .., errors ..;
    //   verdict: ...". BROKEN = after 0 and would 34070 +1; FIXED = after > 0 and fixed 34071 +1.
    public static partial class Handlers
    {
        static void RegisterForcePrefVenueRefresh() { Dispatcher.Register("prefvenue_force", ForcePrefVenueRefresh); }

        static int[] PvrCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 34072) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return (int[])c.Clone();
        }

        static object ForcePrefVenueRefresh(Args a)
        {
            RequireLive();
            Sim sim = Sim.ActiveActor;
            if (sim == null || sim.Autonomy == null || sim.Autonomy.PreferredVenues == null) throw new McpException("prefvenue_force: no active Sim with autonomy");
            MethodInfo after = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type fx = asm.GetType("Ts3Fixes.Fixes", false);
                if (fx != null && (after = fx.GetMethod("PvrAfter", BindingFlags.Public | BindingFlags.Static)) != null) break;
            }
            if (after == null) throw new McpException("prefvenue_force: Ts3Fixes.Fixes.PvrAfter not found (older package)");
            Dictionary<IMetaObject, bool> pv = sim.Autonomy.PreferredVenues;
            Dictionary<IMetaObject, bool> keep = new Dictionary<IMetaObject, bool>(pv);
            int n0 = pv.Count, n1;
            int[] before, aft;
            try
            {
                pv.Clear();
                before = PvrCounters();
                after.Invoke(null, new object[] { sim });
                aft = PvrCounters();
                n1 = pv.Count;
            }
            finally
            {
                pv.Clear();
                foreach (KeyValuePair<IMetaObject, bool> kv in keep) pv[kv.Key] = kv.Value;
            }
            int would = aft[34070] - before[34070], fixedN = aft[34071] - before[34071], err = aft[34072] - before[34072];
            bool? on = ModOn("prefvenuerefresh");
            string verdict = err > 0 ? "NOBUG" : n1 == 0 && would == 1 && fixedN == 0 ? "BROKEN" : n1 > 0 && fixedN == 1 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "prefvenuerefresh force (switch " + (on == true ? "on" : "off") + "): venues before " + n0 + ", emptied 0, after " + n1
                + "; would " + would + ", fixed " + fixedN + ", errors " + err + "; verdict: " + verdict;
            res["would_34070"] = would; res["fixed_34071"] = fixedN; res["errors_34072"] = err;
            return res;
        }
    }
}
