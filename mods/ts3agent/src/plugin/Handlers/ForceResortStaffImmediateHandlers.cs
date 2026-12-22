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

        static Lot sRsfLot;
        static ResortMaintenance sRsfSvc;
        static ServiceSituation sRsfSit;
        static int[] sRsfBase;
        static long sRsfTicks;
        const int kRsfWould = 30130, kRsfFixed = 30131, kRsfErr = 30132;

        static int[] RsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kRsfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool RsfResortLot(Lot l) { return l != null && !l.IsWorldLot && l.GetObjects<IResortTower>().Length > 0; }

        static object ForceResortStaffImmediate(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo")
            {
                bool had = sRsfSit != null;
                if (sRsfSit != null) { try { sRsfSit.Exit(); } catch (Exception) { } sRsfSit = null; }
                Dictionary<string, object> u = Util.Obj(); u["situation_ended"] = had; return u;
            }
            if (op == "setup")
            {
                sRsfLot = null;
                Household hh = Household.ActiveHousehold;
                foreach (Lot l in LotManager.AllLots)
                {
                    if (!RsfResortLot(l)) continue;
                    if (sRsfLot == null || (hh != null && l.Household == hh)) sRsfLot = l;
                }
                if (sRsfLot == null) throw new McpException("resortstaffimmediate_force: no lot with a resort tower in this world (needs Island Paradise, e.g. Baseline-IP-Spring)");
                sRsfSvc = ResortMaintenanceHigh.Instance;
                if (sRsfSvc == null) throw new McpException("resortstaffimmediate_force: EA's ResortMaintenanceHigh service is not running");
                sRsfSit = null;
                sRsfBase = (int[])RsfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["lot"] = sRsfLot.Name; r["lot_id"] = sRsfLot.LotId.ToString(); r["towers"] = sRsfLot.GetObjects<IResortTower>().Length;
                return r;
            }
            if (sRsfLot == null || sRsfSvc == null) throw new McpException("resortstaffimmediate_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo check = typeof(Service).GetMethod("CheckForAssignment", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
                if (check == null) throw new McpException("resortstaffimmediate_force: Service.CheckForAssignment not found");
                sRsfBase = (int[])RsfCounters().Clone();
                List<ServiceSituation> before = new List<ServiceSituation>();
                foreach (Sim s in sRsfLot.GetSims()) { ServiceSituation ss = s.GetSituationOfType<ServiceSituation>(); if (ss != null) before.Add(ss); }
                sRsfSvc.MakeServiceRequest(sRsfLot, true, ObjectGuid.InvalidObjectGuid, true, 1);
                ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), sRsfSvc, check))();  // bind-ok: concrete; hooked, so Invoke would throw
                sRsfSit = null;
                foreach (Situation s in Situation.sAllSituations)
                {
                    ServiceSituation ss = s as ServiceSituation;
                    if (ss != null && ss.Service == sRsfSvc && ss.Lot == sRsfLot && !before.Contains(ss)) sRsfSit = ss;
                }
                sRsfTicks = SimClock.CurrentTime().Ticks;
                Dictionary<string, object> t = Util.Obj();
                t["worker"] = sRsfSit != null && sRsfSit.Worker != null ? sRsfSit.Worker.FullName : null;
                t["immediate"] = sRsfSit != null && sRsfSit.Immediate;
                InteractionInstance head = sRsfSit != null && sRsfSit.Worker != null ? sRsfSit.Worker.InteractionQueue.GetHeadInteraction() : null;
                t["queued"] = head != null ? head.GetType().FullName : null;
                if (sRsfSit == null) throw new McpException("resortstaffimmediate_force: EA made no maintenance situation on the lot (pool or request refused)");
                return t;
            }
            if (op != "read") throw new McpException("resortstaffimmediate_force: op setup|trigger|read|undo");
            if (sRsfBase == null || sRsfSit == null) throw new McpException("resortstaffimmediate_force: run op trigger before read");
            int[] c = RsfCounters();
            int would = c[kRsfWould] - sRsfBase[kRsfWould], fix = c[kRsfFixed] - sRsfBase[kRsfFixed], err = c[kRsfErr] - sRsfBase[kRsfErr];
            bool? on = ModOn("resortstaffimmediate");
            Sim w = sRsfSit.Worker;
            InteractionInstance cur = w != null && w.InteractionQueue != null ? w.InteractionQueue.GetHeadInteraction() : null;
            float mins = SimClock.ElapsedTime(TimeUnit.Minutes, new DateAndTime(sRsfTicks));
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 ? "BROKEN" : fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "resortstaffimmediate force (switch " + (on == true ? "on" : "off") + "): maintenance worker " + (w != null ? w.FullName : "?")
                + " on " + sRsfLot.Name + ", Immediate " + sRsfSit.Immediate + ", " + mins.ToString("0.0") + " sim-min since the hire, now running "
                + (cur != null ? cur.GetType().Name : "nothing") + "; waiting exits kept " + would + ", skipped " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_30130"] = would; res["fixed_30131"] = fix; res["errors_30132"] = err;
            return res;
        }
    }
}
