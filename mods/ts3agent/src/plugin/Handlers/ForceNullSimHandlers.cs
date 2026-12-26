using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Vehicles;

namespace Ts3Agent
{
    // nullsim_force (repro nullsimguard-force, docs/2235): EA's two null Sim script errors, called directly.
    //   {op: "setup", which: "boat"|"daycare"}  remembers which call; nothing in the world is changed.
    //   {op: "trigger"} takes the counters, calls EA's Boat.AreSimsUsingTheSameBoat({ null }) (what GoHereWithSituation.
    //                   ReserveFollowers passes after the situation's CleanUp) or DaycareSituation.GetDaycareSituationForSim(null)
    //                   once, catches what it throws, takes the counters again.
    //   {op: "read"}    line "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's counter deltas.
    //                   BROKEN = EA's body met the null and threw (would up, fixed 0); FIXED = the guard answered without a
    //                   throw (fixed up, would 0).
    //   {op: "undo"}    nothing to undo (kept for the repro shape).
    public static partial class Handlers
    {
        static string sNsgWhich;
        static string sNsgThrew, sNsgAnswer;
        static int[] sNsgBase, sNsgAfter;

        static void RegisterForceNullSim() { Dispatcher.Register("nullsim_force", ForceNullSim); }

        static int[] NsgCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 12355) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without NullSimGuard.cs would counters)");
            return c;
        }

        static object ForceNullSim(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { Dictionary<string, object> u = Util.Obj(); u["undone"] = false; return u; }
            if (op == "setup")
            {
                string w = a.Str("which", "");
                if (w != "boat" && w != "daycare") throw new McpException("nullsim_force: which boat|daycare");
                sNsgWhich = w; sNsgBase = null; sNsgAfter = null; sNsgThrew = null; sNsgAnswer = null;
                Dictionary<string, object> r0 = Util.Obj();
                r0["which"] = w;
                return r0;
            }
            if (sNsgWhich == null) throw new McpException("nullsim_force: run op setup first");
            bool boat = sNsgWhich == "boat";
            int kWould = boat ? 12354 : 12355, kFixed = boat ? 12350 : 12352, kErr = boat ? 12351 : 12353;
            string sw = boat ? "boatsamenull" : "daycaresitnull";
            if (op == "trigger")
            {
                sNsgBase = (int[])NsgCounters().Clone();
                sNsgThrew = "nothing";
                try
                {
                    if (boat) sNsgAnswer = Boat.AreSimsUsingTheSameBoat(new Sim[] { null }).ToString();
                    else sNsgAnswer = DaycareSituation.GetDaycareSituationForSim(null) == null ? "null" : "a situation";
                }
                catch (Exception e) { sNsgThrew = e.GetType().Name; sNsgAnswer = "none"; }
                sNsgAfter = (int[])NsgCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["threw"] = sNsgThrew; t["answer"] = sNsgAnswer;
                return t;
            }
            if (op != "read") throw new McpException("nullsim_force: op setup|trigger|read|undo");
            if (sNsgAfter == null) throw new McpException("nullsim_force: run op trigger before read");
            int would = sNsgAfter[kWould] - sNsgBase[kWould], fixd = sNsgAfter[kFixed] - sNsgBase[kFixed], err = sNsgAfter[kErr] - sNsgBase[kErr];
            bool? on = ModOn(sw);
            bool threw = sNsgThrew != "nothing";
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && threw ? "BROKEN" : fixd > 0 && would == 0 && !threw ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + (boat ? "Boat.AreSimsUsingTheSameBoat({ null })" : "DaycareSituation.GetDaycareSituationForSim(null)")
                + " threw " + sNsgThrew + ", answer " + sNsgAnswer + "; case seen and EA's code ran " + would + ", fix acted " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kWould] = would; res["fixed_" + kFixed] = fixd; res["errors_" + kErr] = err;
            return res;
        }
    }
}
