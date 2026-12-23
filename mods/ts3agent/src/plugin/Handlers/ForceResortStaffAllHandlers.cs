using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // resortstaffall_force (repro resortstaffall-force, docs/2807): EA's ResortWorker hires one worker per service pass.
    //   {op: "setup"}   picks the resort lot (Isla Paradiso) with the most objects the ResortWorker service staffs in the
    //                   current shift (at least 2), moves the active Sim there (cancels its queue; the lot then counts as
    //                   visited, as EA's FindAssignmentForObject asks) and ends the service of each of those objects with
    //                   EA's own ResortWorker.EndService (the workers leave, as at a shift end).
    //   {op: "trigger"} runs one EA service pass for ResortWorker (Service.CheckForAssignment, the call Service.Simulate makes)
    //                   and counts the lot's objects that have a worker before and after. Counters taken right before.
    //   {op: "read"}    line "resortstaffall force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = one pass left objects unstaffed (would up); FIXED = one pass staffed all (extra up).
    public static partial class Handlers
    {
        static void RegisterForceResortStaffAll() { Dispatcher.Register("resortstaffall_force", ForceResortStaffAll); }

        const BindingFlags kRsalAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static Lot sRsalLot;
        static List<ObjectGuid> sRsalObjs;
        static int sRsalBefore, sRsalAfter, sRsalHires;
        static int[] sRsalBase, sRsalEnd;
        static readonly int[] kRsalSlots = { 30170, 30171, 30172, 30173, 30174, 30360, 30361, 30362 };

        static int[] RsalCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 30362) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Dictionary<ObjectGuid, ResortWorker.WorkerInfo> RsalInfo()
        {
            ResortWorker rw = ResortWorker.Instance;
            if (rw == null) throw new McpException("resortstaffall_force: no ResortWorker service (Island Paradise not installed or not loaded)");
            FieldInfo f = typeof(ResortWorker).GetField("mWorkerInfo", kRsalAll);
            Dictionary<ObjectGuid, ResortWorker.WorkerInfo> d = f != null ? f.GetValue(rw) as Dictionary<ObjectGuid, ResortWorker.WorkerInfo> : null;
            if (d == null) throw new McpException("resortstaffall_force: ResortWorker.mWorkerInfo not found");
            return d;
        }

        // objects of the ResortWorker service in the current shift on open resorts, by lot
        static Dictionary<Lot, List<ObjectGuid>> RsalByLot()
        {
            SetHoursDialog.Shifts shift = ResortWorker.GetShiftForTime(SimClock.CurrentTime());
            Dictionary<Lot, List<ObjectGuid>> by = new Dictionary<Lot, List<ObjectGuid>>();
            foreach (KeyValuePair<ObjectGuid, ResortWorker.WorkerInfo> kv in RsalInfo())
            {
                GameObject go = GameObject.GetObject(kv.Key);
                if (go == null || !go.InWorld) continue;
                ResortStaffedObjectComponent comp = go.ResortStaffedObjectComponent;
                Lot lot = go.LotCurrent;
                if (comp == null || (shift & comp.Shifts) == 0 || comp.MoonlightingSim != null || lot == null || lot.ResortManager == null || lot.ResortManager.Closed) continue;
                List<ObjectGuid> l;
                if (!by.TryGetValue(lot, out l)) { l = new List<ObjectGuid>(); by[lot] = l; }
                l.Add(kv.Key);
            }
            return by;
        }

        static int RsalStaffed()
        {
            Dictionary<ObjectGuid, ResortWorker.WorkerInfo> d = RsalInfo();
            int n = 0;
            foreach (ObjectGuid id in sRsalObjs)
            {
                ResortWorker.WorkerInfo i;
                if (d.TryGetValue(id, out i) && i != null && i.Situation != null) n++;
            }
            return n;
        }

        static object ForceResortStaffAll(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim aa = Sim.ActiveActor;
                if (aa == null) throw new McpException("resortstaffall_force: no active Sim");
                sRsalLot = null; sRsalObjs = null;
                foreach (KeyValuePair<Lot, List<ObjectGuid>> kv in RsalByLot())
                    if (kv.Value.Count >= 2 && (sRsalObjs == null || kv.Value.Count > sRsalObjs.Count)) { sRsalLot = kv.Key; sRsalObjs = kv.Value; }
                if (sRsalLot == null) throw new McpException("resortstaffall_force: no open resort with 2+ objects staffed by ResortWorker in this shift (needs Island Paradise's world)");
                if (aa.LotCurrent != sRsalLot)
                {
                    aa.InteractionQueue.CancelAllInteractions();
                    aa.SetPosition(Service.GetPositionInRandomLot(sRsalLot));
                }
                MethodInfo end = typeof(ResortWorker).GetMethod("EndService", kRsalAll);
                if (end == null) throw new McpException("resortstaffall_force: ResortWorker.EndService not found");
                Dictionary<ObjectGuid, ResortWorker.WorkerInfo> d = RsalInfo();
                foreach (ObjectGuid id in sRsalObjs) end.Invoke(ResortWorker.Instance, new object[] { d[id] });
                sRsalBase = null; sRsalEnd = null;
                Dictionary<string, object> r = Util.Obj();
                r["lot"] = sRsalLot.Name; r["objects"] = sRsalObjs.Count; r["staffed_after_end"] = RsalStaffed(); r["active_on_lot"] = aa.LotCurrent == sRsalLot;
                return r;
            }
            if (sRsalLot == null || sRsalObjs == null) throw new McpException("resortstaffall_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo cfa = typeof(Service).GetMethod("CheckForAssignment", kRsalAll);
                if (cfa == null) throw new McpException("resortstaffall_force: Service.CheckForAssignment not found");
                sRsalBefore = RsalStaffed();
                sRsalBase = (int[])RsalCounters().Clone();
                ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), ResortWorker.Instance, cfa))();  // bind-ok: concrete; hooked, so Invoke would throw
                sRsalEnd = (int[])RsalCounters().Clone();
                sRsalAfter = RsalStaffed();
                sRsalHires = sRsalAfter - sRsalBefore;
                Dictionary<string, object> t = Util.Obj();
                t["before"] = sRsalBefore; t["after"] = sRsalAfter; t["objects"] = sRsalObjs.Count;
                return t;
            }
            if (op != "read") throw new McpException("resortstaffall_force: op setup|trigger|read");
            if (sRsalEnd == null) throw new McpException("resortstaffall_force: run op trigger before read");
            int[] dl = new int[kRsalSlots.Length];
            for (int i = 0; i < kRsalSlots.Length; i++) dl[i] = sRsalEnd[kRsalSlots[i]] - sRsalBase[kRsalSlots[i]];
            bool? on = ModOn("resortstaffall");
            int n = sRsalObjs.Count;
            string verdict = dl[4] > 0 || dl[7] > 0 ? "NOBUG" : on != true && dl[0] > 0 && sRsalAfter < n ? "BROKEN"
                : on == true && dl[1] > 0 && sRsalAfter == n ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "resortstaffall force (switch " + (on == true ? "on" : "off") + "): one ResortWorker pass on " + sRsalLot.Name + ": " + n
                + " objects in this shift, staffed " + sRsalBefore + " -> " + sRsalAfter + "; would " + dl[0] + ", extra rounds " + dl[1] + ", desk first " + dl[2]
                + ", capped " + dl[3] + ", errors " + dl[4] + ", valid would " + dl[5] + ", valid saved " + dl[6] + ", valid errors " + dl[7] + "; verdict: " + verdict;
            res["would_30170"] = dl[0]; res["extra_30171"] = dl[1]; res["errors_30174"] = dl[4]; res["valid_saved_30361"] = dl[6];
            return res;
        }
    }
}
