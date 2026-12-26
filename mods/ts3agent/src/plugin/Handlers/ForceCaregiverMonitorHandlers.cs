using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Agent
{
    // caregivermonitor_force (repro caregivermonitor-force, docs/4104): CaregiverRoutingMonitor.StartMonitoring creates a monitor and
    // a repeating alarm only to remove both in the same call when enough caregivers remain.
    //   {op: "setup"}   picks the active household and its home lot; it must have no monitor for that lot. Remembers the counters.
    //   {op: "trigger"} EA's CaregiverRoutingMonitor.StartMonitoring(household, lot) (static, synchronous), then reads whether a monitor
    //                   for that lot exists afterwards (EA removes it again in the "enough, stop" case, so it must be absent either way).
    //   {op: "read"}    line "caregivermonitor force (lazy on|off): <household>; monitor after: absent|present; would N, skipped N,
    //                   errors N; verdict: BROKEN|FIXED|NOBUG" + counter deltas. BROKEN = EA built and dropped a monitor (would 38241
    //                   rose); FIXED = none built (skipped 38240 rose), monitor absent; NOBUG = the household needs a monitor (EA's
    //                   path ran) or the counters did not move.
    public static partial class Handlers
    {
        static void RegisterForceCaregiverMonitor() { Dispatcher.Register("caregivermonitor_force", ForceCaregiverMonitor); }

        static Household sCgfqHh;
        static Lot sCgfqLot;
        static int[] sCgfqBase, sCgfqAfter;
        static string sCgfqAfterState = "";
        const int kCgfqSkip = 38240, kCgfqWould = 38241, kCgfqErr = 38242;
        static readonly FieldInfo sCgfqMonitors = typeof(Household).GetField("mCaregiverRoutingMonitors", BindingFlags.Instance | BindingFlags.NonPublic);

        static int[] CgfqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCgfqErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool CgfqExists()
        {
            if (sCgfqMonitors == null) throw new McpException("caregivermonitor_force: Household.mCaregiverRoutingMonitors not found");
            Dictionary<Lot, CaregiverRoutingMonitor> d = sCgfqMonitors.GetValue(sCgfqHh) as Dictionary<Lot, CaregiverRoutingMonitor>;
            return d != null && d.ContainsKey(sCgfqLot);
        }

        static object ForceCaregiverMonitor(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Household hh = Household.ActiveHousehold;
                if (hh == null || hh.LotHome == null) throw new McpException("caregivermonitor_force: no active household with a home lot");
                sCgfqHh = hh; sCgfqLot = hh.LotHome;
                if (CgfqExists()) throw new McpException("caregivermonitor_force: a caregiver monitor is already running for the home lot");
                sCgfqBase = (int[])CgfqCounters().Clone(); sCgfqAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["household"] = hh.Name; r["lot"] = sCgfqLot.LotId;
                return r;
            }
            if (sCgfqHh == null || sCgfqBase == null) throw new McpException("caregivermonitor_force: run op setup first");
            if (op == "trigger")
            {
                sCgfqBase = (int[])CgfqCounters().Clone();
                try { CaregiverRoutingMonitor.StartMonitoring(sCgfqHh, sCgfqLot); }
                finally { sCgfqAfter = (int[])CgfqCounters().Clone(); sCgfqAfterState = CgfqExists() ? "present" : "absent"; }
                Dictionary<string, object> t = Util.Obj();
                t["monitor_after"] = sCgfqAfterState;
                return t;
            }
            if (op != "read") throw new McpException("caregivermonitor_force: op setup|trigger|read");
            if (sCgfqAfter == null) throw new McpException("caregivermonitor_force: run op trigger before read");
            int[] c = sCgfqAfter, b = sCgfqBase;
            int w = c[kCgfqWould] - b[kCgfqWould], s = c[kCgfqSkip] - b[kCgfqSkip], err = c[kCgfqErr] - b[kCgfqErr];
            bool? on = ModOn("caregivermonitorlazy");
            bool absent = sCgfqAfterState == "absent";
            string verdict = err > 0 ? "NOBUG" : absent && w >= 1 && s == 0 ? "BROKEN" : absent && s >= 1 && w == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "caregivermonitor force (lazy " + (on == true ? "on" : "off") + "): " + sCgfqHh.Name + "; monitor after: " + sCgfqAfterState
                + "; would " + w + ", skipped " + s + ", errors " + err + "; verdict: " + verdict;
            res["would_38241"] = w; res["skipped_38240"] = s; res["errors_38242"] = err;
            return res;
        }
    }
}
