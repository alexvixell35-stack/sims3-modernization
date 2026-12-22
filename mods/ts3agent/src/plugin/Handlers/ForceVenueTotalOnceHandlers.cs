using System;
using System.Collections.Generic;
using Sims3.Gameplay.Autonomy;

namespace Ts3Agent
{
    // venuetotalonce_force (repro venuetotalonce-force, docs/3022): MetaAutonomyManager.CalculateTotalDesiredNumSims (the hourly
    // town population curve) reads every venue's type and tuning 24 times; the hook reads them once.
    //   {op: "setup"}   takes the counters.
    //   {op: "trigger"} calls EA's CalculateTotalDesiredNumSims `calls` times (default 3; the hook runs inside it when it is in)
    //                   and keeps the 24 hourly totals. The counters are taken right before and after.
    //   {op: "read"}    line "venuetotalonce force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = EA's 24-pass loop ran (would up); FIXED = the hook built the curve (fixed up).
    public static partial class Handlers
    {
        static void RegisterForceVenueTotalOnce() { Dispatcher.Register("venuetotalonce_force", ForceVenueTotalOnce); }

        static int sVtfCalls;
        static float sVtfTotal10;
        static int[] sVtfBase, sVtfAfter;
        const int kVtfWould = 31780, kVtfFixed = 31781, kVtfErr = 31782;

        static int[] VtfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kVtfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceVenueTotalOnce(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sVtfBase = (int[])VtfCounters().Clone();
                sVtfAfter = null;
                int nv = 0;
                foreach (Sims3.Gameplay.Interfaces.IMetaObject v in Sims3.Gameplay.Autonomy.Autonomy.PublicMetaObjects) nv++;
                Dictionary<string, object> r = Util.Obj();
                r["venues"] = nv;
                return r;
            }
            if (sVtfBase == null) throw new McpException("venuetotalonce_force: run op setup first");
            if (op == "trigger")
            {
                sVtfCalls = (int)a.Long("calls", 3);
                if (sVtfCalls < 1 || sVtfCalls > 100) throw new McpException("calls must be 1..100");
                sVtfBase = (int[])VtfCounters().Clone();  // deltas of these synchronous calls only
                for (int i = 0; i < sVtfCalls; i++) MetaAutonomyManager.CalculateTotalDesiredNumSims();
                sVtfAfter = (int[])VtfCounters().Clone();
                sVtfTotal10 = MetaAutonomyManager.GetTotalSimsRequired(10f);
                Dictionary<string, object> t = Util.Obj();
                t["calls"] = sVtfCalls; t["total_10h"] = sVtfTotal10;
                return t;
            }
            if (op != "read") throw new McpException("venuetotalonce_force: op setup|trigger|read");
            if (sVtfAfter == null) throw new McpException("venuetotalonce_force: run op trigger before read");
            int would = sVtfAfter[kVtfWould] - sVtfBase[kVtfWould], fix = sVtfAfter[kVtfFixed] - sVtfBase[kVtfFixed], err = sVtfAfter[kVtfErr] - sVtfBase[kVtfErr];
            bool? on = ModOn("venuetotalonce");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 ? "BROKEN" : fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "venuetotalonce force (switch " + (on == true ? "on" : "off") + "): " + sVtfCalls + " town population curves: EA's 24-pass loops " + would
                + ", hook builds " + fix + ", errors " + err + "; total at 10h " + sVtfTotal10 + "; verdict: " + verdict;
            res["would_31780"] = would; res["fixed_31781"] = fix; res["errors_31782"] = err;
            return res;
        }
    }
}
