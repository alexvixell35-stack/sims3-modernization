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
    //                   current shift (at least 2). Changes nothing.
    //   {op: "trigger"} SIMULATED, one call: ends the service of each of those objects with EA's own ResortWorker.EndService
    //                   (the workers leave, as at a shift end), puts the active Sim on each object's list of using Sims (EA's
    //                   FindAssignmentForObject then takes the resort as visited; nobody is moved), clears the desired worker
    //                   (it is still walking off; #1438 would wait a pass for it) and runs one EA service pass
    //                   (Service.CheckForAssignment, the call Service.Simulate makes). Lists and desired workers are put back.
    //                   In r43-ip22 the active Sim was moved to the road beside the resort, so EA rightly hired nobody.
    //   {op: "read"}    line "resortstaffall force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = one pass left objects unstaffed (would up); FIXED = one pass staffed all (extra up).
    public static partial class Handlers
    {
        static void RegisterForceResortStaffAll() { Dispatcher.Register("resortstaffall_force", ForceResortStaffAll); }

        const BindingFlags kRsalAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static Lot sRsalLot;
        static List<ObjectGuid> sRsalObjs;
        static int sRsalBefore, sRsalAfter;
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

        static void RsalPass(MethodInfo cfa)
        {
            sRsalBefore = RsalStaffed();
            sRsalBase = (int[])RsalCounters().Clone();
            ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), ResortWorker.Instance, cfa))();  // bind-ok: concrete; hooked, so Invoke would throw
            sRsalEnd = (int[])RsalCounters().Clone();
            sRsalAfter = RsalStaffed();
        }

        static object ForceResortStaffAll(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sRsalLot = null; sRsalObjs = null;
                foreach (KeyValuePair<Lot, List<ObjectGuid>> kv in RsalByLot())
                    if (kv.Value.Count >= 2 && (sRsalObjs == null || kv.Value.Count > sRsalObjs.Count)) { sRsalLot = kv.Key; sRsalObjs = kv.Value; }
                if (sRsalLot == null) throw new McpException("resortstaffall_force: no open resort with 2+ objects staffed by ResortWorker in this shift (needs Island Paradise's world)");
                sRsalBase = null; sRsalEnd = null;
                Dictionary<string, object> r = Util.Obj();
                r["lot"] = sRsalLot.Name; r["objects"] = sRsalObjs.Count; r["staffed"] = RsalStaffed();
                return r;
            }
            if (sRsalLot == null || sRsalObjs == null) throw new McpException("resortstaffall_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo cfa = typeof(Service).GetMethod("CheckForAssignment", kRsalAll);
                if (cfa == null) throw new McpException("resortstaffall_force: Service.CheckForAssignment not found");
                MethodInfo end = typeof(ResortWorker).GetMethod("EndService", kRsalAll);
                if (end == null) throw new McpException("resortstaffall_force: ResortWorker.EndService not found");
                Sim aa = Sim.ActiveActor;
                if (aa == null) throw new McpException("resortstaffall_force: no active Sim");
                Dictionary<ObjectGuid, ResortWorker.WorkerInfo> d = RsalInfo();
                List<GameObject> marked = new List<GameObject>();
                Dictionary<ResortWorker.WorkerInfo, ulong> desired = new Dictionary<ResortWorker.WorkerInfo, ulong>();
                try
                {
                    foreach (ObjectGuid id in sRsalObjs)
                    {
                        ResortWorker.WorkerInfo i;
                        GameObject go = GameObject.GetObject(id);
                        if (go == null || !d.TryGetValue(id, out i) || i == null) throw new McpException("resortstaffall_force: a staffed object is gone, run op setup again");
                        end.Invoke(ResortWorker.Instance, new object[] { i });
                        desired[i] = i.DesiredSimDescriptionID;
                        i.DesiredSimDescriptionID = 0;
                        if (!go.ReferenceList.Contains(aa)) { go.ReferenceList.Add(aa); marked.Add(go); }
                    }
                    RsalPass(cfa);
                }
                finally
                {
                    foreach (GameObject go in marked) go.ReferenceList.Remove(aa);
                    foreach (KeyValuePair<ResortWorker.WorkerInfo, ulong> kv in desired) kv.Key.DesiredSimDescriptionID = kv.Value;
                }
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
