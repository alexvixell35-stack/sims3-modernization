using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // resortstaffimmediate_force (repro resortstaffimmediate-force, docs/2803): resort staff asked for "immediately" are
    // created with the flag set only after their situation already queued the waiting ResortTower.ExitTower.
    //   {op: "setup"}   picks a resort lot (a lot with a resort tower, the active household's resort first) and EA's
    //                   ResortMaintenanceHigh service.
    //   {op: "trigger"} EA's own request as ResortManager.HourlyCheck makes it (MakeServiceRequest(lot, active, invalid,
    //                   bImmediate: true, 1)) and EA's Service.CheckForAssignment right away (what Services.Simulate runs
    //                   next): a maintenance worker is made, its situation queues the tower exit, then gets Immediate.
    //                   Counters are taken right before.
    //   {op: "read"}    line "resortstaffimmediate force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = the Immediate worker's exit took EA's wait (would up); FIXED = it skipped it (fixed up).
    //   {op: "undo"}    ends the worker's situation (EA's Exit: the worker leaves).
    public static partial class Handlers
    {
        static void RegisterForceResortStaffImmediate() { Dispatcher.Register("resortstaffimmediate_force", ForceResortStaffImmediate); }

        static Lot sRsfxLot;
        static ResortMaintenance sRsfxSvc;
        static ServiceSituation sRsfxSit;
        static int[] sRsfxBase;
        static long sRsfxTicks;
        const int kRsfxWould = 30130, kRsfxFixed = 30131, kRsfxErr = 30132;

        static int[] RsfxCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kRsfxErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool RsfxResortLot(Lot l) { return l != null && !l.IsWorldLot && l.GetObjects<IResortTower>().Length > 0; }

        static object ForceResortStaffImmediate(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo")
            {
                bool had = sRsfxSit != null;
                if (sRsfxSit != null) { try { sRsfxSit.Exit(); } catch (Exception) { } sRsfxSit = null; }
                Dictionary<string, object> u = Util.Obj(); u["situation_ended"] = had; return u;
            }
            if (op == "setup")
            {
                sRsfxLot = null;
                Household hh = Household.ActiveHousehold;
                foreach (Lot l in LotManager.AllLots)
                {
                    if (!RsfxResortLot(l)) continue;
                    if (sRsfxLot == null || (hh != null && l.Household == hh)) sRsfxLot = l;
                }
                if (sRsfxLot == null) throw new McpException("resortstaffimmediate_force: no lot with a resort tower in this world (needs Island Paradise, e.g. Baseline-IP-Spring)");
                sRsfxSvc = ResortMaintenanceHigh.Instance;
                if (sRsfxSvc == null) throw new McpException("resortstaffimmediate_force: EA's ResortMaintenanceHigh service is not running");
                sRsfxSit = null;
                sRsfxBase = (int[])RsfxCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["lot"] = sRsfxLot.Name; r["lot_id"] = sRsfxLot.LotId.ToString(); r["towers"] = sRsfxLot.GetObjects<IResortTower>().Length;
                return r;
            }
            if (sRsfxLot == null || sRsfxSvc == null) throw new McpException("resortstaffimmediate_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo check = typeof(Service).GetMethod("CheckForAssignment", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
                if (check == null) throw new McpException("resortstaffimmediate_force: Service.CheckForAssignment not found");
                sRsfxBase = (int[])RsfxCounters().Clone();
                List<ServiceSituation> before = new List<ServiceSituation>();
                foreach (Sim s in sRsfxLot.GetSims()) { ServiceSituation ss = s.GetSituationOfType<ServiceSituation>(); if (ss != null) before.Add(ss); }
                sRsfxSvc.MakeServiceRequest(sRsfxLot, true, ObjectGuid.InvalidObjectGuid, true, 1);
                ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), sRsfxSvc, check))();  // bind-ok: concrete; hooked, so Invoke would throw
                sRsfxSit = null;
                foreach (Situation s in Situation.sAllSituations)
                {
                    ServiceSituation ss = s as ServiceSituation;
                    if (ss != null && ss.Service == sRsfxSvc && ss.Lot == sRsfxLot && !before.Contains(ss)) sRsfxSit = ss;
                }
                sRsfxTicks = SimClock.CurrentTime().Ticks;
                Dictionary<string, object> t = Util.Obj();
                t["worker"] = sRsfxSit != null && sRsfxSit.Worker != null ? sRsfxSit.Worker.FullName : null;
                t["immediate"] = sRsfxSit != null && sRsfxSit.Immediate;
                InteractionInstance head = sRsfxSit != null && sRsfxSit.Worker != null ? sRsfxSit.Worker.InteractionQueue.GetHeadInteraction() : null;
                t["queued"] = head != null ? head.GetType().FullName : null;
                if (sRsfxSit == null) throw new McpException("resortstaffimmediate_force: EA made no maintenance situation on the lot (pool or request refused)");
                return t;
            }
            if (op != "read") throw new McpException("resortstaffimmediate_force: op setup|trigger|read|undo");
            if (sRsfxBase == null || sRsfxSit == null) throw new McpException("resortstaffimmediate_force: run op trigger before read");
            int[] c = RsfxCounters();
            int would = c[kRsfxWould] - sRsfxBase[kRsfxWould], fix = c[kRsfxFixed] - sRsfxBase[kRsfxFixed], err = c[kRsfxErr] - sRsfxBase[kRsfxErr];
            bool? on = ModOn("resortstaffimmediate");
            Sim w = sRsfxSit.Worker;
            InteractionInstance cur = w != null && w.InteractionQueue != null ? w.InteractionQueue.GetHeadInteraction() : null;
            float mins = SimClock.ElapsedTime(TimeUnit.Minutes, new DateAndTime(sRsfxTicks));
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 ? "BROKEN" : fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "resortstaffimmediate force (switch " + (on == true ? "on" : "off") + "): maintenance worker " + (w != null ? w.FullName : "?")
                + " on " + sRsfxLot.Name + ", Immediate " + sRsfxSit.Immediate + ", " + mins.ToString("0.0") + " sim-min since the hire, now running "
                + (cur != null ? cur.GetType().Name : "nothing") + "; waiting exits kept " + would + ", skipped " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_30130"] = would; res["fixed_30131"] = fix; res["errors_30132"] = err;
            return res;
        }
    }
}
