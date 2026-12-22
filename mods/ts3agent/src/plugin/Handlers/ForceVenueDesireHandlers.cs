using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interfaces;

namespace Ts3Agent
{
    // venuedesire_force (repro venuedesirecalc-force, docs/3025): EA's venue population math asks the engine for the
    // processor level, world type and moon on every call and calls the Theatre / Stadium / EquestrianCenter desire function
    // by reflection. Exact efficiency switches: the repro shows which path ran (counters) and that the answers are EA's.
    //   {op: "setup"}   counts the public venues with a tuning and those whose tuning names a desire function (a RabbitHole);
    //                   fails when the world has none of the latter (the save must have a theatre or stadium).
    //   {op: "trigger"} runs EA's hourly MetaAutonomyManager.CalculateTotalDesiredNumSims `runs` times (default 3): 24 hours
    //                   x every public venue through DesiredNumSims. The counters are taken right before and after.
    //   {op: "read"}    line "venuedesire force (const on|off, fn on|off): ...; verdict: EAPATH|MEMO|MIXED" + counter deltas.
    //                   EAPATH = only the would counters moved (both switches off); MEMO = only the fixed counters moved.
    public static partial class Handlers
    {
        static void RegisterForceVenueDesire() { Dispatcher.Register("venuedesire_force", ForceVenueDesire); }

        static int sVdfVenues, sVdfFnVenues, sVdfRuns;
        static int[] sVdfBase, sVdfAfter;
        const int kVdfCWould = 31800, kVdfCFixed = 31801, kVdfCErr = 31802, kVdfFWould = 31810, kVdfFFixed = 31811, kVdfFErr = 31812;

        static int[] VdfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kVdfFErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceVenueDesire(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sVdfVenues = sVdfFnVenues = 0;
                foreach (IMetaObject v in Sims3.Gameplay.Autonomy.Autonomy.PublicMetaObjects)
                {
                    MetaAutonomyTuning t = v != null ? MetaAutonomyManager.GetTuning(v.GetMetaAutonomyVenueType()) : null;
                    if (t == null) continue;
                    sVdfVenues++;
                    if (t.DesiredSimFunction != null && v is RabbitHole) sVdfFnVenues++;
                }
                if (sVdfFnVenues == 0) throw new McpException("venuedesire_force: no venue in this world whose tuning names a desire function (theatre, stadium, equestrian center)");
                sVdfBase = (int[])VdfCounters().Clone();
                sVdfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["venues"] = sVdfVenues; r["function_venues"] = sVdfFnVenues;
                return r;
            }
            if (sVdfBase == null) throw new McpException("venuedesire_force: run op setup first");
            if (op == "trigger")
            {
                sVdfRuns = (int)a.Long("runs", 3);
                if (sVdfRuns < 1 || sVdfRuns > 50) throw new McpException("runs must be 1..50");
                sVdfBase = (int[])VdfCounters().Clone();  // deltas of these synchronous calls only
                for (int i = 0; i < sVdfRuns; i++) MetaAutonomyManager.CalculateTotalDesiredNumSims();
                sVdfAfter = (int[])VdfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["runs"] = sVdfRuns; t["total_at_noon"] = MetaAutonomyManager.GetTotalSimsRequired(12f);
                return t;
            }
            if (op != "read") throw new McpException("venuedesire_force: op setup|trigger|read");
            if (sVdfAfter == null) throw new McpException("venuedesire_force: run op trigger before read");
            int cw = sVdfAfter[kVdfCWould] - sVdfBase[kVdfCWould], cf = sVdfAfter[kVdfCFixed] - sVdfBase[kVdfCFixed], ce = sVdfAfter[kVdfCErr] - sVdfBase[kVdfCErr];
            int fw = sVdfAfter[kVdfFWould] - sVdfBase[kVdfFWould], ff = sVdfAfter[kVdfFFixed] - sVdfBase[kVdfFFixed], fe = sVdfAfter[kVdfFErr] - sVdfBase[kVdfFErr];
            bool cOn = ModOn("venuedesireconst") == true, fOn = ModOn("venuedesirefn") == true;
            string verdict = ce + fe > 0 ? "MIXED"
                : cw > 0 && fw > 0 && cf == 0 && ff == 0 ? "EAPATH"
                : cf > 0 && ff > 0 && cw == 0 && fw == 0 ? "MEMO" : "MIXED";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "venuedesire force (const " + (cOn ? "on" : "off") + ", fn " + (fOn ? "on" : "off") + "): " + sVdfRuns + " hourly venue totals over "
                + sVdfVenues + " venues (" + sVdfFnVenues + " with a desire function): const would " + cw + ", fixed " + cf + ", errors " + ce
                + "; fn would " + fw + ", fixed " + ff + ", errors " + fe + "; verdict: " + verdict;
            res["const_would_31800"] = cw; res["const_fixed_31801"] = cf; res["fn_would_31810"] = fw; res["fn_fixed_31811"] = ff;
            return res;
        }
    }
}
