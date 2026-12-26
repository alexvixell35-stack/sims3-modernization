using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;

namespace Ts3Agent
{
    // homecountmemo_force (repro homecountmemo-force, docs/4304): EA recounts every Sim at home on every meta autonomy search.
    //   {op: "trigger"} EA's Sim.CalculateNumSimsAtHomeOrGoingHome 5 times in one synchronous call (no sim time passes, as for
    //                   searches inside one sim-minute), then the count EA's own loop gives (at home or running GoHome) for
    //                   comparison with EA's static. Counters taken around the call.
    //   {op: "read"}    line "homecountmemo force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = 5 full counts
    //                   (would 4); FIXED = memo reused (fixed >= 4) and the reused count equals a fresh one.
    public static partial class Handlers
    {
        static void RegisterForceHomeCountMemo() { Dispatcher.Register("homecountmemo_force", ForceHomeCountMemo); }

        static int[] sHcfqBase, sHcfqAfter;
        static int sHcfqStatic = -1, sHcfqFresh = -2;

        static int[] HcfqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 39442) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceHomeCountMemo(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "trigger")
            {
                sHcfqBase = (int[])HcfqCounters().Clone();
                for (int i = 0; i < 5; i++) Sim.CalculateNumSimsAtHomeOrGoingHome();
                sHcfqAfter = (int[])HcfqCounters().Clone();
                sHcfqStatic = Sim.GetCachedNumSimsAtHomeOrGoingHome;
                int n = 0;
                foreach (Sim s in Sim.VisibleActors)
                    if (s != null && (s.IsAtHome || s.CurrentInteraction is Sims3.Gameplay.Core.GoHome)) n++;
                sHcfqFresh = n;
                Dictionary<string, object> t = Util.Obj();
                t["count"] = sHcfqStatic; t["fresh"] = sHcfqFresh;
                return t;
            }
            if (op != "read") throw new McpException("homecountmemo_force: op trigger|read");
            if (sHcfqAfter == null) throw new McpException("homecountmemo_force: run op trigger before read");
            int would = sHcfqAfter[39441] - sHcfqBase[39441], fixedN = sHcfqAfter[39440] - sHcfqBase[39440], err = sHcfqAfter[39442] - sHcfqBase[39442];
            bool same = sHcfqStatic == sHcfqFresh;
            bool? on = ModOn("homecountmemo");
            string verdict = err > 0 || !same ? "NOBUG" : would >= 4 && fixedN == 0 ? "BROKEN" : fixedN >= 4 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> o = Util.Obj();
            o["line"] = "homecountmemo force (switch " + (on == true ? "on" : "off") + "): 5 searches' counts, at home or going home " + sHcfqStatic
                + " (fresh loop " + sHcfqFresh + ", " + (same ? "same" : "DIFFERENT") + "); would " + would + ", fixed " + fixedN + ", errors " + err + "; verdict: " + verdict;
            o["would_39441"] = would; o["fixed_39440"] = fixedN; o["errors_39442"] = err;
            return o;
        }
    }
}
