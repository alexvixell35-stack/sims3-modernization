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
    // resortsparewait_force (repro resortsparewait-force, docs/2811): EA hires a spare while an object's desired worker
    // still walks off the lot.
    //   {op: "setup"}   picks the open resort (Isla Paradiso) with the most ResortWorker objects in this shift, moves the
    //                   active Sim there (queue cancelled; the lot then counts as visited), runs EA service passes
    //                   (Service.CheckForAssignment, at most objects + 2) until every one of them has a worker, makes the
    //                   worker of one object its desired worker (WorkerInfo.DesiredSimDescriptionID, EA's own field) and ends
    //                   that object's service with EA's EndService: the worker leaves, still on the lot.
    //   {op: "trigger"} runs two EA service passes and records who works the object after each.
    //   {op: "read"}    line "resortsparewait force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = a spare was hired in pass 1 (would up); FIXED = pass 1 waited (fixed up) and pass 2 hired
    //                   (staffed again after one pass: the bound).
    public static partial class Handlers
    {
        static void RegisterForceResortSpareWait() { Dispatcher.Register("resortsparewait_force", ForceResortSpareWait); }

        const BindingFlags kRswfAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static Lot sRswfLot;
        static List<ObjectGuid> sRswfObjs;
        static ObjectGuid sRswfObj;
        static ulong sRswfWant, sRswfCur1, sRswfCur2;
        static bool sRswfStaffed1, sRswfStaffed2;
        static int[] sRswfBase, sRswfEnd;
        static readonly int[] kRswfSlots = { 30210, 30211, 30212, 30213 };

        static int[] RswfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 30213) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Dictionary<ObjectGuid, ResortWorker.WorkerInfo> RswfInfo()
        {
            ResortWorker rw = ResortWorker.Instance;
            if (rw == null) throw new McpException("resortsparewait_force: no ResortWorker service (Island Paradise not installed or not loaded)");
            FieldInfo f = typeof(ResortWorker).GetField("mWorkerInfo", kRswfAll);
            Dictionary<ObjectGuid, ResortWorker.WorkerInfo> d = f != null ? f.GetValue(rw) as Dictionary<ObjectGuid, ResortWorker.WorkerInfo> : null;
            if (d == null) throw new McpException("resortsparewait_force: ResortWorker.mWorkerInfo not found");
            return d;
        }

        static void RswfPass()
        {
            MethodInfo cfa = typeof(Service).GetMethod("CheckForAssignment", kRswfAll);
            if (cfa == null) throw new McpException("resortsparewait_force: Service.CheckForAssignment not found");
            ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), ResortWorker.Instance, cfa))();  // bind-ok: concrete; hooked, so Invoke would throw
        }

        static int RswfStaffedCount()
        {
            Dictionary<ObjectGuid, ResortWorker.WorkerInfo> d = RswfInfo();
            int n = 0;
            foreach (ObjectGuid id in sRswfObjs) { ResortWorker.WorkerInfo i; if (d.TryGetValue(id, out i) && i.Situation != null) n++; }
            return n;
        }

        static object ForceResortSpareWait(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim aa = Sim.ActiveActor;
                if (aa == null) throw new McpException("resortsparewait_force: no active Sim");
                SetHoursDialog.Shifts shift = ResortWorker.GetShiftForTime(SimClock.CurrentTime());
                Dictionary<Lot, List<ObjectGuid>> by = new Dictionary<Lot, List<ObjectGuid>>();
                foreach (KeyValuePair<ObjectGuid, ResortWorker.WorkerInfo> kv in RswfInfo())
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
                sRswfLot = null; sRswfObjs = null;
                foreach (KeyValuePair<Lot, List<ObjectGuid>> kv in by)
                    if (sRswfObjs == null || kv.Value.Count > sRswfObjs.Count) { sRswfLot = kv.Key; sRswfObjs = kv.Value; }
                if (sRswfLot == null) throw new McpException("resortsparewait_force: no open resort with an object staffed by ResortWorker in this shift (needs Island Paradise's world)");
                if (aa.LotCurrent != sRswfLot)
                {
                    aa.InteractionQueue.CancelAllInteractions();
                    aa.SetPosition(Service.GetPositionInRandomLot(sRswfLot));
                }
                for (int i = 0; i < sRswfObjs.Count + 2 && RswfStaffedCount() < sRswfObjs.Count; i++) RswfPass();
                Dictionary<ObjectGuid, ResortWorker.WorkerInfo> d = RswfInfo();
                ResortWorker.WorkerInfo info = null;
                foreach (ObjectGuid id in sRswfObjs)
                    if (d[id].Situation != null && d[id].CurrentSimDescriptionID != 0) { sRswfObj = id; info = d[id]; break; }
                if (info == null) throw new McpException("resortsparewait_force: no object of the lot got a worker from EA's passes");
                info.DesiredSimDescriptionID = info.CurrentSimDescriptionID;
                sRswfWant = info.DesiredSimDescriptionID;
                MethodInfo end = typeof(ResortWorker).GetMethod("EndService", kRswfAll);
                if (end == null) throw new McpException("resortsparewait_force: ResortWorker.EndService not found");
                end.Invoke(ResortWorker.Instance, new object[] { info });
                SimDescription want = SimDescription.Find(sRswfWant);
                sRswfBase = null; sRswfEnd = null;
                Dictionary<string, object> r = Util.Obj();
                r["lot"] = sRswfLot.Name; r["objects"] = sRswfObjs.Count; r["worker"] = want != null ? want.FullName : "?";
                r["worker_on_lot"] = want != null && want.CreatedSim != null && want.CreatedSim.LotCurrent == sRswfLot;
                return r;
            }
            if (sRswfLot == null) throw new McpException("resortsparewait_force: run op setup first");
            if (op == "trigger")
            {
                SimDescription want = SimDescription.Find(sRswfWant);
                if (want == null || want.CreatedSim == null || want.CreatedSim.LotCurrent != sRswfLot) throw new McpException("resortsparewait_force: the leaving worker is no longer on the lot (run op setup again)");
                sRswfBase = (int[])RswfCounters().Clone();
                RswfPass();
                ResortWorker.WorkerInfo info = RswfInfo()[sRswfObj];
                sRswfStaffed1 = info.Situation != null; sRswfCur1 = info.CurrentSimDescriptionID;
                RswfPass();
                info = RswfInfo()[sRswfObj];
                sRswfStaffed2 = info.Situation != null; sRswfCur2 = info.CurrentSimDescriptionID;
                sRswfEnd = (int[])RswfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["pass1_staffed"] = sRswfStaffed1; t["pass2_staffed"] = sRswfStaffed2;
                return t;
            }
            if (op != "read") throw new McpException("resortsparewait_force: op setup|trigger|read");
            if (sRswfEnd == null) throw new McpException("resortsparewait_force: run op trigger before read");
            int[] dl = new int[kRswfSlots.Length];
            for (int i = 0; i < kRswfSlots.Length; i++) dl[i] = sRswfEnd[kRswfSlots[i]] - sRswfBase[kRswfSlots[i]];
            bool? on = ModOn("resortsparewait");
            bool spare1 = sRswfStaffed1 && sRswfCur1 != sRswfWant;
            string verdict = dl[3] > 0 ? "NOBUG" : on != true && dl[0] > 0 && spare1 ? "BROKEN"
                : on == true && dl[1] > 0 && !sRswfStaffed1 && sRswfStaffed2 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "resortsparewait force (switch " + (on == true ? "on" : "off") + "): " + sRswfLot.Name + ", desired worker leaving on the lot: pass 1 "
                + (sRswfStaffed1 ? (spare1 ? "spare hired" : "desired hired") : "waited") + ", pass 2 " + (sRswfStaffed2 ? "staffed" : "unstaffed")
                + "; would " + dl[0] + ", fixed " + dl[1] + ", fallback " + dl[2] + ", errors " + dl[3] + "; verdict: " + verdict;
            res["would_30210"] = dl[0]; res["fixed_30211"] = dl[1]; res["fallback_30212"] = dl[2]; res["errors_30213"] = dl[3];
            return res;
        }
    }
}
