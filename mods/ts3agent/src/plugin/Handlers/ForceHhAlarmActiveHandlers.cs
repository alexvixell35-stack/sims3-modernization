using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Services;

namespace Ts3Agent
{
    // hhalarmactive_force (repro hhalarmactive-force, docs/3805): the repo man alarm of a household that is no longer active
    // fires (as after a household switch: EA arms it only while active and never removes it on a switch).
    //   {op: "setup"}   picks an NPC household with a home lot that has no repo man requested or assigned.
    //   {op: "trigger"} calls EA's private Household.TriggerRepoman on it (what the 24-hour alarm calls), counters around it.
    //   {op: "read"}    "hhalarmactive force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = repo man requested
    //                   for the NPC lot (would 36450 up); FIXED = not requested (fixed 36451 up).
    //   {op: "undo"}    clears the request with EA's Service.ClearServiceForLot if this step made it.
    public static partial class Handlers
    {
        delegate void HafRepoFn();
        static void RegisterForceHhAlarmActive() { Dispatcher.Register("hhalarmactive_force", ForceHhAlarmActive); }

        static Household sHafHh;
        static bool sHafRequested;
        static int[] sHafBase, sHafAfter;
        const int kHafWould = 36450, kHafFixed = 36451, kHafErr = 36452;

        static int[] HafCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kHafErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceHhAlarmActive(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                HafUndo();
                Repoman rm = Repoman.Instance;
                if (rm == null) throw new McpException("hhalarmactive_force: no Repoman service");
                foreach (Household h in Household.sHouseholdList)
                    if (h != null && h != Household.ActiveHousehold && !h.IsSpecialHousehold && h.LotHome != null
                        && !rm.IsServiceRequested(h.LotHome) && !rm.IsAnySimAssignedToLot(h.LotHome)) { sHafHh = h; break; }
                if (sHafHh == null) throw new McpException("hhalarmactive_force: no NPC household with a home lot free of the repo man");
                sHafBase = (int[])HafCounters().Clone(); sHafAfter = null; sHafRequested = false;
                Dictionary<string, object> r = Util.Obj(); r["household"] = sHafHh.Name; return r;
            }
            if (op == "undo") { bool had = sHafHh != null; HafUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sHafHh == null || sHafBase == null) throw new McpException("hhalarmactive_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = typeof(Household).GetMethod("TriggerRepoman", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                if (m == null) throw new McpException("hhalarmactive_force: Household.TriggerRepoman not found");
                sHafBase = (int[])HafCounters().Clone();
                ((HafRepoFn)Delegate.CreateDelegate(typeof(HafRepoFn), sHafHh, m))();  // bind-ok: EA's concrete TriggerRepoman (hooked: Invoke threw TargetException in the 12-22 load)
                sHafAfter = (int[])HafCounters().Clone();
                sHafRequested = Repoman.Instance.IsServiceRequested(sHafHh.LotHome);
                Dictionary<string, object> t = Util.Obj(); t["requested"] = sHafRequested; return t;
            }
            if (op != "read") throw new McpException("hhalarmactive_force: op setup|trigger|read|undo");
            if (sHafAfter == null) throw new McpException("hhalarmactive_force: run op trigger before read");
            int would = sHafAfter[kHafWould] - sHafBase[kHafWould], fixd = sHafAfter[kHafFixed] - sHafBase[kHafFixed], err = sHafAfter[kHafErr] - sHafBase[kHafErr];
            bool? on = ModOn("hhalarmactive");
            string verdict = err > 0 ? "NOBUG" : sHafRequested && would > 0 && fixd == 0 ? "BROKEN" : !sHafRequested && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "hhalarmactive force (switch " + (on == true ? "on" : "off") + "): repo man alarm of " + sHafHh.Name + " (not active): repo man requested "
                + sHafRequested + "; stale alarms run by EA " + would + ", skipped " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_36450"] = would; res["fixed_36451"] = fixd; res["errors_36452"] = err;
            return res;
        }

        static void HafUndo()
        {
            try { if (sHafHh != null && sHafRequested && sHafHh.LotHome != null && Repoman.Instance != null) Repoman.Instance.ClearServiceForLot(sHafHh.LotHome); }
            finally { sHafHh = null; sHafRequested = false; }
        }
    }
}
