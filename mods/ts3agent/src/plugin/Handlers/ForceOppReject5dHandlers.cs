using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // oppreject5d_force (repro oppreject5d-force, docs/3500): EA forgets a refused opportunity after (now - stamp) >= 5 * 1440,
    // ticks against minutes (about 192 sim-minutes instead of 5 sim-days).
    //   {op: "setup"}   puts two refusals with guids no opportunity has into the active Sim's OpportunityHistory: one stamped
    //                   8,000 ticks ago (about 3.6 sim-hours: past EA's limit, inside 5 days), one 280,000 ticks ago (past 5 days)
    //   {op: "trigger"} calls OpportunityHistory.UpdateRejectedOpportunities (the Sim's own updates may prune first; counters
    //                   are read from setup on)
    //   {op: "read"}    line "oppreject5d force (switch off|on): young <kept|dropped>, old <kept|dropped>; would .., kept ..,
    //                   dropped .., errors ..; verdict: BROKEN|FIXED|NOBUG". BROKEN = the young refusal was dropped and would
    //                   34600 went up; FIXED = young kept, old dropped, kept 34601 and dropped 34602 up.
    //   {op: "undo"}    takes both entries out.
    public static partial class Handlers
    {
        static void RegisterForceOppReject5d() { Dispatcher.Register("oppreject5d_force", ForceOppReject5d); }

        const ulong kOrjYoung = 0x7E5E4E4E0BB00001UL, kOrjOld = 0x7E5E4E4E0BB00002UL;
        const int kOrjW = 34600, kOrjK = 34601, kOrjD = 34602, kOrjE = 34603;
        static OpportunityHistory sOrjHist;
        static int[] sOrjBase;
        static bool sOrjTriggered;

        static int[] OrjCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kOrjE) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Dictionary<ulong, float> OrjDict(OpportunityHistory h)
        {
            FieldInfo f = typeof(OpportunityHistory).GetField("mUserRejectedOpportunities", BindingFlags.Instance | BindingFlags.NonPublic);
            if (f == null) throw new McpException("oppreject5d_force: OpportunityHistory.mUserRejectedOpportunities not found");
            Dictionary<ulong, float> d = f.GetValue(h) as Dictionary<ulong, float>;
            if (d == null) throw new McpException("oppreject5d_force: the rejection table is null");
            return d;
        }

        static object ForceOppReject5d(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sOrjHist != null; OrjUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                OrjUndo();
                Sim sim = Sim.ActiveActor;
                if (sim == null || sim.SimDescription == null || sim.SimDescription.OpportunityHistory == null) throw new McpException("oppreject5d_force: no active Sim with an opportunity history");
                OpportunityHistory h = sim.SimDescription.OpportunityHistory;
                Dictionary<ulong, float> d = OrjDict(h);
                float now = (float)SimClock.CurrentTicks;
                sOrjBase = (int[])OrjCounters().Clone();
                d[kOrjYoung] = now - 8000f;
                d[kOrjOld] = now - 280000f;
                sOrjHist = h; sOrjTriggered = false;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sim.FullName; r["entries"] = d.Count;
                return r;
            }
            if (sOrjHist == null) throw new McpException("oppreject5d_force: run op setup first");
            if (op == "trigger")
            {
                sOrjHist.UpdateRejectedOpportunities();
                sOrjTriggered = true;
                Dictionary<string, object> t = Util.Obj();
                t["young"] = OrjDict(sOrjHist).ContainsKey(kOrjYoung); t["old"] = OrjDict(sOrjHist).ContainsKey(kOrjOld);
                return t;
            }
            if (op != "read") throw new McpException("oppreject5d_force: op setup|trigger|read|undo");
            if (!sOrjTriggered) throw new McpException("oppreject5d_force: run op trigger before read");
            Dictionary<ulong, float> dd = OrjDict(sOrjHist);
            bool young = dd.ContainsKey(kOrjYoung), old = dd.ContainsKey(kOrjOld);
            int[] c = OrjCounters();
            int w = c[kOrjW] - sOrjBase[kOrjW], k = c[kOrjK] - sOrjBase[kOrjK], dr = c[kOrjD] - sOrjBase[kOrjD], e = c[kOrjE] - sOrjBase[kOrjE];
            bool? on = ModOn("oppreject5d");
            string verdict = e > 0 ? "NOBUG" : !young && !old && w >= 1 && k == 0 ? "BROKEN" : young && !old && k >= 1 && dr >= 1 && w == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "oppreject5d force (switch " + (on == true ? "on" : "off") + "): young " + (young ? "kept" : "dropped") + ", old " + (old ? "kept" : "dropped")
                + "; would " + w + ", kept " + k + ", dropped " + dr + ", errors " + e + "; verdict: " + verdict;
            res["would_34600"] = w; res["kept_34601"] = k; res["dropped_34602"] = dr; res["errors_34603"] = e;
            return res;
        }

        static void OrjUndo()
        {
            try { if (sOrjHist != null) { Dictionary<ulong, float> d = OrjDict(sOrjHist); d.Remove(kOrjYoung); d.Remove(kOrjOld); } }
            finally { sOrjHist = null; sOrjBase = null; sOrjTriggered = false; }
        }
    }
}
