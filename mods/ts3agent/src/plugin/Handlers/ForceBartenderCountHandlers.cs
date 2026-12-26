using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // bartender_force (repro bartendercount-force, docs/2581): BartenderService.NeedsAssignment answers
    // sNumAdditionalBartenders < sNumAdditionalBartendersRequested for a lot that is not requested but has a bartender on the job;
    // the two counts outlive the first bartender (its Dispose zeroes only sFirstBartender), so stale counts hire extra bartenders.
    //   {op: "setup"}   a real hire on the active household's home lot: EA's MakeServiceRequest, then EA's own service pass
    //                   (BartenderService.Simulate, at most 3 passes) until a bartender is on the job there (EA withdraws the
    //                   request when it assigns). Reuses a bartender already on the job.
    //   {op: "trigger"} with the request withdrawn: EA's three statics set to the stale state (no first bartender, 1 extra asked,
    //                   0 assigned), counters taken, EA's NeedsAssignment(home lot) called once (bound delegate, through the swap),
    //                   counters taken again, the three statics put back in the same call (no service pass sees them).
    //   {op: "read"}    line "bartendercount force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's counter deltas.
    //                   BROKEN = EA answers yes on the stale counts (would up, fixed 0); FIXED = no (fixed up, would 0).
    //   {op: "undo"}    the request withdrawn and the bartender this step hired sent away (EA's SetToLeave).
    public static partial class Handlers
    {
        delegate bool BtfNeedsFn(Lot lot);
        const int kBtfWould = 14500, kBtfFixed = 13610, kBtfErr = 13612;
        static Lot sBtfLot;
        static Sim sBtfWorker;
        static bool sBtfHired, sBtfAnswer;
        static string sBtfFacts;
        static int[] sBtfBase, sBtfAfter;

        static void RegisterForceBartenderCount() { Dispatcher.Register("bartender_force", ForceBartenderCount); }

        static int[] BtfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kBtfWould) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without BartenderCount.cs)");
            return c;
        }

        static object ForceBartenderCount(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            BartenderService svc = BartenderService.Instance;
            if (svc == null) throw new McpException("bartender_force: no BartenderService in this world");
            if (op == "undo")
            {
                Dictionary<string, object> u = Util.Obj();
                bool sent = false;
                if (sBtfLot != null) svc.MakeServiceRequest(sBtfLot, false, ObjectGuid.InvalidObjectGuid);
                if (sBtfHired && sBtfWorker != null && !sBtfWorker.HasBeenDestroyed)
                {
                    ServiceSituation s = ServiceSituation.FindServiceSituationInvolving(sBtfWorker);
                    if (s != null) { s.SetToLeave(); sent = true; }
                }
                sBtfHired = false; sBtfWorker = null;
                u["sent_away"] = sent;
                return u;
            }
            if (op == "setup")
            {
                Household hh = Household.ActiveHousehold;
                if (hh == null || hh.LotHome == null) throw new McpException("bartender_force: the active household has no home lot");
                Lot lot = hh.LotHome;
                sBtfHired = false;
                if (!svc.IsAnySimAssignedToLot(lot))
                {
                    svc.MakeServiceRequest(lot, true, ObjectGuid.InvalidObjectGuid);
                    for (int i = 0; i < 3 && !svc.IsAnySimAssignedToLot(lot); i++) svc.Simulate();  // EA's own pass: pool, then the assignment
                    if (!svc.IsAnySimAssignedToLot(lot)) { svc.MakeServiceRequest(lot, false, ObjectGuid.InvalidObjectGuid); throw new McpException("bartender_force: EA assigned no bartender to " + lot.Name + " after 3 service passes"); }
                    sBtfHired = true;
                }
                List<Sim> on = svc.GetSimsAssignedToLot(lot);
                sBtfLot = lot; sBtfWorker = on.Count > 0 ? on[0] : null;
                sBtfBase = null; sBtfAfter = null;
                sBtfFacts = "home lot " + lot.Name + ", bartender on the job " + (sBtfWorker != null ? sBtfWorker.FullName : "?") + (sBtfHired ? " (hired by this step)" : " (already there)");
                Dictionary<string, object> r0 = Util.Obj();
                r0["facts"] = sBtfFacts;
                return r0;
            }
            if (sBtfLot == null) throw new McpException("bartender_force: run op setup first");
            if (op == "trigger")
            {
                svc.MakeServiceRequest(sBtfLot, false, ObjectGuid.InvalidObjectGuid);  // the second branch: not requested, one assigned
                if (svc.IsServiceRequested(sBtfLot) || !svc.IsAnySimAssignedToLot(sBtfLot)) throw new McpException("bartender_force: the lot is still requested or has no bartender on the job");
                MethodInfo m = typeof(BartenderService).GetMethod("NeedsAssignment", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly, null, new Type[] { typeof(Lot) }, null);
                if (m == null) throw new McpException("bartender_force: BartenderService.NeedsAssignment not found");
                BtfNeedsFn fn = (BtfNeedsFn)Delegate.CreateDelegate(typeof(BtfNeedsFn), svc, m);  // bind-ok: BartenderService.NeedsAssignment is the concrete override
                ulong first = BartenderService.sFirstBartender;
                int asked = BartenderService.sNumAdditionalBartendersRequested, extra = BartenderService.sNumAdditionalBartenders;
                try
                {
                    BartenderService.sFirstBartender = 0;  // the first bartender gone (its Dispose zeroes only this)
                    BartenderService.sNumAdditionalBartendersRequested = 1;
                    BartenderService.sNumAdditionalBartenders = 0;
                    sBtfBase = (int[])BtfCounters().Clone();
                    sBtfAnswer = fn(sBtfLot);
                    sBtfAfter = (int[])BtfCounters().Clone();
                }
                finally
                {
                    BartenderService.sFirstBartender = first;
                    BartenderService.sNumAdditionalBartendersRequested = asked;
                    BartenderService.sNumAdditionalBartenders = extra;
                }
                Dictionary<string, object> t = Util.Obj();
                t["needs_assignment"] = sBtfAnswer;
                return t;
            }
            if (op != "read") throw new McpException("bartender_force: op setup|trigger|read|undo");
            if (sBtfAfter == null) throw new McpException("bartender_force: run op trigger before read");
            int would = sBtfAfter[kBtfWould] - sBtfBase[kBtfWould], fixd = sBtfAfter[kBtfFixed] - sBtfBase[kBtfFixed], err = sBtfAfter[kBtfErr] - sBtfBase[kBtfErr];
            bool? sw = ModOn("bartendercount");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sBtfAnswer ? "BROKEN" : fixd > 0 && would == 0 && !sBtfAnswer ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "bartendercount force (switch " + (sw == true ? "on" : "off") + "): " + sBtfFacts + ", not requested, stale counts (no first bartender, 1 extra asked, 0 assigned), NeedsAssignment "
                + sBtfAnswer + "; case seen and EA's code ran " + would + ", fix acted " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kBtfWould] = would; res["fixed_" + kBtfFixed] = fixd; res["errors_" + kBtfErr] = err;
            return res;
        }
    }
}
