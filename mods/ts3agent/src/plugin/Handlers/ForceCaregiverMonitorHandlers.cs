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

        static Household sCgfHh;
        static Lot sCgfLot;
        static int[] sCgfBase, sCgfAfter;
        static string sCgfAfterState = "";
        const int kCgfSkip = 38240, kCgfWould = 38241, kCgfErr = 38242;
        static readonly FieldInfo sCgfMonitors = typeof(Household).GetField("mCaregiverRoutingMonitors", BindingFlags.Instance | BindingFlags.NonPublic);

        static int[] CgfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCgfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool CgfExists()
        {
            if (sCgfMonitors == null) throw new McpException("caregivermonitor_force: Household.mCaregiverRoutingMonitors not found");
            Dictionary<Lot, CaregiverRoutingMonitor> d = sCgfMonitors.GetValue(sCgfHh) as Dictionary<Lot, CaregiverRoutingMonitor>;
            return d != null && d.ContainsKey(sCgfLot);
        }

        static object ForceCaregiverMonitor(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Household hh = Household.ActiveHousehold;
                if (hh == null || hh.LotHome == null) throw new McpException("caregivermonitor_force: no active household with a home lot");
                sCgfHh = hh; sCgfLot = hh.LotHome;
                if (CgfExists()) throw new McpException("caregivermonitor_force: a caregiver monitor is already running for the home lot");
                sCgfBase = (int[])CgfCounters().Clone(); sCgfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["household"] = hh.Name; r["lot"] = sCgfLot.LotId;
                return r;
            }
            if (sCgfHh == null || sCgfBase == null) throw new McpException("caregivermonitor_force: run op setup first");
            if (op == "trigger")
            {
                sCgfBase = (int[])CgfCounters().Clone();
                try { CaregiverRoutingMonitor.StartMonitoring(sCgfHh, sCgfLot); }
                finally { sCgfAfter = (int[])CgfCounters().Clone(); sCgfAfterState = CgfExists() ? "present" : "absent"; }
                Dictionary<string, object> t = Util.Obj();
                t["monitor_after"] = sCgfAfterState;
                return t;
            }
            if (op != "read") throw new McpException("caregivermonitor_force: op setup|trigger|read");
            if (sCgfAfter == null) throw new McpException("caregivermonitor_force: run op trigger before read");
            int[] c = sCgfAfter, b = sCgfBase;
            int w = c[kCgfWould] - b[kCgfWould], s = c[kCgfSkip] - b[kCgfSkip], err = c[kCgfErr] - b[kCgfErr];
            bool? on = ModOn("caregivermonitorlazy");
            bool absent = sCgfAfterState == "absent";
            string verdict = err > 0 ? "NOBUG" : absent && w >= 1 && s == 0 ? "BROKEN" : absent && s >= 1 && w == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "caregivermonitor force (lazy " + (on == true ? "on" : "off") + "): " + sCgfHh.Name + "; monitor after: " + sCgfAfterState
                + "; would " + w + ", skipped " + s + ", errors " + err + "; verdict: " + verdict;
            res["would_38241"] = w; res["skipped_38240"] = s; res["errors_38242"] = err;
            return res;
        }
    }
}
