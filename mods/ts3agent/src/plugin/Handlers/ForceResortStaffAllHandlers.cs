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

        const BindingFlags kRsfAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static Lot sRsfLot;
        static List<ObjectGuid> sRsfObjs;
        static int sRsfBefore, sRsfAfter, sRsfHires;
        static int[] sRsfBase, sRsfEnd;
        static readonly int[] kRsfSlots = { 30170, 30171, 30172, 30173, 30174, 30360, 30361, 30362 };

        static int[] RsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 30362) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Dictionary<ObjectGuid, ResortWorker.WorkerInfo> RsfInfo()
        {
            ResortWorker rw = ResortWorker.Instance;
            if (rw == null) throw new McpException("resortstaffall_force: no ResortWorker service (Island Paradise not installed or not loaded)");
            FieldInfo f = typeof(ResortWorker).GetField("mWorkerInfo", kRsfAll);
            Dictionary<ObjectGuid, ResortWorker.WorkerInfo> d = f != null ? f.GetValue(rw) as Dictionary<ObjectGuid, ResortWorker.WorkerInfo> : null;
            if (d == null) throw new McpException("resortstaffall_force: ResortWorker.mWorkerInfo not found");
            return d;
        }

        // objects of the ResortWorker service in the current shift on open resorts, by lot
        static Dictionary<Lot, List<ObjectGuid>> RsfByLot()
        {
            SetHoursDialog.Shifts shift = ResortWorker.GetShiftForTime(SimClock.CurrentTime());
            Dictionary<Lot, List<ObjectGuid>> by = new Dictionary<Lot, List<ObjectGuid>>();
            foreach (KeyValuePair<ObjectGuid, ResortWorker.WorkerInfo> kv in RsfInfo())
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

        static int RsfStaffed()
        {
            Dictionary<ObjectGuid, ResortWorker.WorkerInfo> d = RsfInfo();
            int n = 0;
            foreach (ObjectGuid id in sRsfObjs)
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
                sRsfLot = null; sRsfObjs = null;
                foreach (KeyValuePair<Lot, List<ObjectGuid>> kv in RsfByLot())
                    if (kv.Value.Count >= 2 && (sRsfObjs == null || kv.Value.Count > sRsfObjs.Count)) { sRsfLot = kv.Key; sRsfObjs = kv.Value; }
                if (sRsfLot == null) throw new McpException("resortstaffall_force: no open resort with 2+ objects staffed by ResortWorker in this shift (needs Island Paradise's world)");
                if (aa.LotCurrent != sRsfLot)
                {
                    aa.InteractionQueue.CancelAllInteractions();
                    aa.SetPosition(Service.GetPositionInRandomLot(sRsfLot));
                }
                MethodInfo end = typeof(ResortWorker).GetMethod("EndService", kRsfAll);
                if (end == null) throw new McpException("resortstaffall_force: ResortWorker.EndService not found");
                Dictionary<ObjectGuid, ResortWorker.WorkerInfo> d = RsfInfo();
                foreach (ObjectGuid id in sRsfObjs) end.Invoke(ResortWorker.Instance, new object[] { d[id] });
                sRsfBase = null; sRsfEnd = null;
                Dictionary<string, object> r = Util.Obj();
                r["lot"] = sRsfLot.Name; r["objects"] = sRsfObjs.Count; r["staffed_after_end"] = RsfStaffed(); r["active_on_lot"] = aa.LotCurrent == sRsfLot;
                return r;
            }
            if (sRsfLot == null || sRsfObjs == null) throw new McpException("resortstaffall_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo cfa = typeof(Service).GetMethod("CheckForAssignment", kRsfAll);
                if (cfa == null) throw new McpException("resortstaffall_force: Service.CheckForAssignment not found");
                sRsfBefore = RsfStaffed();
                sRsfBase = (int[])RsfCounters().Clone();
                ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), ResortWorker.Instance, cfa))();  // bind-ok: concrete; hooked, so Invoke would throw
                sRsfEnd = (int[])RsfCounters().Clone();
                sRsfAfter = RsfStaffed();
                sRsfHires = sRsfAfter - sRsfBefore;
                Dictionary<string, object> t = Util.Obj();
                t["before"] = sRsfBefore; t["after"] = sRsfAfter; t["objects"] = sRsfObjs.Count;
                return t;
            }
            if (op != "read") throw new McpException("resortstaffall_force: op setup|trigger|read");
            if (sRsfEnd == null) throw new McpException("resortstaffall_force: run op trigger before read");
            int[] dl = new int[kRsfSlots.Length];
            for (int i = 0; i < kRsfSlots.Length; i++) dl[i] = sRsfEnd[kRsfSlots[i]] - sRsfBase[kRsfSlots[i]];
            bool? on = ModOn("resortstaffall");
            int n = sRsfObjs.Count;
            string verdict = dl[4] > 0 || dl[7] > 0 ? "NOBUG" : on != true && dl[0] > 0 && sRsfAfter < n ? "BROKEN"
                : on == true && dl[1] > 0 && sRsfAfter == n ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "resortstaffall force (switch " + (on == true ? "on" : "off") + "): one ResortWorker pass on " + sRsfLot.Name + ": " + n
                + " objects in this shift, staffed " + sRsfBefore + " -> " + sRsfAfter + "; would " + dl[0] + ", extra rounds " + dl[1] + ", desk first " + dl[2]
                + ", capped " + dl[3] + ", errors " + dl[4] + ", valid would " + dl[5] + ", valid saved " + dl[6] + ", valid errors " + dl[7] + "; verdict: " + verdict;
            res["would_30170"] = dl[0]; res["extra_30171"] = dl[1]; res["errors_30174"] = dl[4]; res["valid_saved_30361"] = dl[6];
            return res;
        }
    }
}
