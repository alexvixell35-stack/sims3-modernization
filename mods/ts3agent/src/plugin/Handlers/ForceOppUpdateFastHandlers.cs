using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // oppupdatefast_force (repro oppupdatefast-force, docs/3506): EA's UpdateOpportunities allocates 7 lists on every call even
    // for a Sim with no opportunity.
    //   {op: "setup"}   picks an instantiated Sim (active household first) with an opportunity manager, no opportunity and
    //                   nothing queued from travel; records its rejected-opportunity table
    //   {op: "trigger"} calls EA's UpdateOpportunities on it 500 times and measures the managed heap growth
    //   {op: "read"}    line "oppupdatefast force (switch off|on): calls 500, heap +<bytes>, same rejected <bool>; would .., fast ..,
    //                   errors ..; verdict: BROKEN|FIXED|NOBUG". BROKEN = would up by 500 (EA's full body ran each time);
    //                   FIXED = fast up by 500 and the rejected table the same as EA leaves it.
    //   {op: "undo"}    nothing to put back (read-only on game state).
    public static partial class Handlers
    {
        static void RegisterForceOppUpdateFast() { Dispatcher.Register("oppupdatefast_force", ForceOppUpdateFast); }

        const int kOufW = 34648, kOufF = 34649, kOufE = 34650, kOufCalls = 500;
        static Sim sOufSim;
        static int sOufRejBefore, sOufRejAfter;
        static long sOufHeap;
        static bool sOufTrig;
        static int[] sOufBase;

        static int[] OufCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kOufE) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static int OufRejected(Sim s)
        {
            OpportunityHistory h = s.SimDescription.OpportunityHistory;
            FieldInfo f = typeof(OpportunityHistory).GetField("mUserRejectedOpportunities", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            System.Collections.ICollection d = f == null ? null : f.GetValue(h) as System.Collections.ICollection;
            return d == null ? -1 : d.Count;
        }

        static object ForceOppUpdateFast(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sOufSim != null; sOufSim = null; sOufTrig = false; sOufBase = null; Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                sOufSim = null;
                FieldInfo rf = typeof(OpportunityManager).GetField("mOppsRemovedDuringTravelBecauseOfNullSourceOrTarget", BindingFlags.Instance | BindingFlags.NonPublic);
                List<Sim> all = new List<Sim>(Sims3.Gameplay.Queries.GetObjects<Sim>());
                all.Sort(delegate (Sim x, Sim y) { return (y.IsInActiveHousehold ? 1 : 0) - (x.IsInActiveHousehold ? 1 : 0); });
                foreach (Sim s in all)
                {
                    if (s.HasBeenDestroyed || s.SimDescription == null || s.SimDescription.OpportunityHistory == null || s.OpportunityManager == null) continue;
                    List<Opportunity> rem = rf == null ? null : rf.GetValue(s.OpportunityManager) as List<Opportunity>;
                    if (s.OpportunityManager.Count != 0 || rem == null || rem.Count != 0) continue;
                    sOufSim = s; break;
                }
                if (sOufSim == null) throw new McpException("oppupdatefast_force: no instantiated Sim without opportunities");
                sOufRejBefore = OufRejected(sOufSim); sOufTrig = false; sOufBase = (int[])OufCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sOufSim.FullName; r["rejected"] = sOufRejBefore;
                return r;
            }
            if (sOufSim == null) throw new McpException("oppupdatefast_force: run op setup first");
            if (op == "trigger")
            {
                long before = GC.GetTotalMemory(false);
                for (int i = 0; i < kOufCalls; i++) sOufSim.OpportunityManager.UpdateOpportunities();
                sOufHeap = GC.GetTotalMemory(false) - before;
                sOufRejAfter = OufRejected(sOufSim);
                sOufTrig = true;
                Dictionary<string, object> t = Util.Obj();
                t["heap"] = sOufHeap; t["rejected"] = sOufRejAfter;
                return t;
            }
            if (op != "read") throw new McpException("oppupdatefast_force: op setup|trigger|read|undo");
            if (!sOufTrig) throw new McpException("oppupdatefast_force: run op trigger before read");
            int[] k = OufCounters();
            int w = k[kOufW] - sOufBase[kOufW], f2 = k[kOufF] - sOufBase[kOufF], e = k[kOufE] - sOufBase[kOufE];
            bool same = sOufRejAfter <= sOufRejBefore;
            bool? on = ModOn("oppupdatefast");
            string verdict = e > 0 ? "NOBUG" : w >= kOufCalls && f2 == 0 ? "BROKEN" : f2 >= kOufCalls && w == 0 && same ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "oppupdatefast force (switch " + (on == true ? "on" : "off") + "): calls " + kOufCalls + ", heap +" + sOufHeap + ", same rejected " + same
                + "; would " + w + ", fast " + f2 + ", errors " + e + "; verdict: " + verdict;
            res["would_34648"] = w; res["fast_34649"] = f2; res["errors_34650"] = e;
            return res;
        }
    }
}
