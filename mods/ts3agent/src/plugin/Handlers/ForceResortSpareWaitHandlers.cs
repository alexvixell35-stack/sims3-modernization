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
    // still walks off the lot. SIMULATED: no service pass is waited for, EA's FindAssignmentForObject is called for one object.
    //   {op: "setup"}   picks a ResortWorker object of an open resort, takes a free Sim of EA's pool (GetHireableSimDescriptions)
    //                   and puts him on that lot (Service.CreateSim): the desired worker whose service has just ended.
    //   {op: "trigger"} in one command: the object gets that Sim as desired worker and no worker, the lot counts as owned,
    //                   EA's FindAssignmentForObject runs twice (a hire is entered with EA's AddAssignment) and who works the
    //                   object after each is recorded; the hire is ended with EA's EndService, object and deed are put back.
    //   {op: "read"}    line "resortsparewait force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = a spare was hired in pass 1 (would up); FIXED = pass 1 waited (fixed up) and pass 2 hired
    //                   (staffed again after one pass: the bound).
    //   {op: "undo"}    takes the desired worker's Sim out of the world again (he stays in EA's pool).
    public static partial class Handlers
    {
        static void RegisterForceResortSpareWait() { Dispatcher.Register("resortsparewait_force", ForceResortSpareWait); }

        const BindingFlags kRswfAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static Lot sRswfLot;
        static ObjectGuid sRswfObj;
        static Sim sRswfSim;
        static ulong sRswfWant, sRswfCur1;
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

        delegate bool RswfFindFn(ObjectGuid id, ResortWorker.WorkerInfo info, SetHoursDialog.Shifts shift, ref ServiceSituation situation, ref Lot lot, ref Sim sim);
        delegate void RswfAddFn(Sim sim, Lot lot, ServiceSituation situation);
        delegate void RswfEndFn(ResortWorker.WorkerInfo info);

        static Delegate RswfFn(Type fn, Type on, string name)
        {
            MethodInfo m = on.GetMethod(name, kRswfAll);
            if (m == null) throw new McpException("resortsparewait_force: " + on.Name + "." + name + " not found");
            return Delegate.CreateDelegate(fn, ResortWorker.Instance, m);  // bind-ok: concrete; hooked, so Invoke would throw
        }

        // One service pass for the object, as Service.CheckForAssignment does it.
        static void RswfPass(ResortWorker.WorkerInfo info, SetHoursDialog.Shifts shift)
        {
            ServiceSituation situation = null; Lot lot = null; Sim sim = null;
            if (((RswfFindFn)RswfFn(typeof(RswfFindFn), typeof(ResortWorker), "FindAssignmentForObject"))(sRswfObj, info, shift, ref situation, ref lot, ref sim))
                ((RswfAddFn)RswfFn(typeof(RswfAddFn), typeof(Service), "AddAssignment"))(sim, lot, situation);
        }

        static ResortStaffedObjectComponent RswfComp(ObjectGuid id)
        {
            GameObject go = GameObject.GetObject(id);
            ResortStaffedObjectComponent c = go != null && go.InWorld ? go.ResortStaffedObjectComponent : null;
            return c == null || c.Shifts == SetHoursDialog.Shifts.None || c.MoonlightingSim != null || go.LotCurrent == null || go.LotCurrent.ResortManager == null || go.LotCurrent.ResortManager.Closed ? null : c;
        }

        static void RswfUndo()
        {
            if (sRswfSim != null && !sRswfSim.HasBeenDestroyed) sRswfSim.Destroy();
            sRswfSim = null;
        }

        static object ForceResortSpareWait(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                RswfUndo();
                sRswfLot = null; sRswfBase = null; sRswfEnd = null;
                foreach (KeyValuePair<ObjectGuid, ResortWorker.WorkerInfo> kv in RswfInfo())
                    if (RswfComp(kv.Key) != null) { sRswfObj = kv.Key; sRswfLot = GameObject.GetObject(kv.Key).LotCurrent; break; }
                if (sRswfLot == null) throw new McpException("resortsparewait_force: no open resort with an object for a ResortWorker (needs Island Paradise's world)");
                SimDescription want = ResortWorker.Instance.GetHireableSimDescriptions(1)[0];
                sRswfWant = want.SimDescriptionId;
                sRswfSim = ResortWorker.Instance.CreateSim(sRswfLot, want);
                if (sRswfSim == null) throw new McpException("resortsparewait_force: EA made no Sim for the worker");
                sRswfSim.SetPosition(Service.GetPositionInRandomLot(sRswfLot));
                Dictionary<string, object> r = Util.Obj();
                r["lot"] = sRswfLot.Name; r["object"] = GameObject.GetObject(sRswfObj).GetType().Name;
                return r;
            }
            if (op == "undo") { bool had = sRswfSim != null; RswfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sRswfLot == null) throw new McpException("resortsparewait_force: run op setup first");
            if (op == "trigger")
            {
                ResortStaffedObjectComponent comp = RswfComp(sRswfObj);
                ResortWorker.WorkerInfo info;
                if (comp == null || !RswfInfo().TryGetValue(sRswfObj, out info)) throw new McpException("resortsparewait_force: the object is gone or closed (run op setup again)");
                if (sRswfSim == null || sRswfSim.HasBeenDestroyed || sRswfSim.LotCurrent != sRswfLot) throw new McpException("resortsparewait_force: the leaving worker is not on the lot (run op setup again)");
                SetHoursDialog.Shifts shift = (comp.Shifts & SetHoursDialog.Shifts.Day) != 0 ? SetHoursDialog.Shifts.Day : (comp.Shifts & SetHoursDialog.Shifts.Night) != 0 ? SetHoursDialog.Shifts.Night : SetHoursDialog.Shifts.Graveyard;
                Sims3.Gameplay.RealEstate.RealEstateManager re = Household.ActiveHousehold.RealEstateManager;
                List<Sims3.Gameplay.RealEstate.PropertyData> deeds = (List<Sims3.Gameplay.RealEstate.PropertyData>)typeof(Sims3.Gameplay.RealEstate.RealEstateManager).GetField("mAllProperties", kRswfAll).GetValue(re);
                Sims3.Gameplay.RealEstate.PropertyData deed = re.FindProperty(sRswfLot) == null ? new Sims3.Gameplay.RealEstate.PropertyData.Venue(sRswfLot, re) : null;
                ServiceSituation wasSit = info.Situation;
                ulong wasCur = info.CurrentSimDescriptionID, wasWant = info.DesiredSimDescriptionID;
                SetHoursDialog.Shifts wasShift = info.CurrentShift;
                sRswfBase = (int[])RswfCounters().Clone();
                try
                {
                    if (deed != null) deeds.Add(deed);  // EA hires for an owned or a visited resort only
                    info.Situation = null; info.CurrentSimDescriptionID = 0; info.DesiredSimDescriptionID = sRswfWant;
                    RswfPass(info, shift);
                    sRswfStaffed1 = info.Situation != null; sRswfCur1 = info.CurrentSimDescriptionID;
                    RswfPass(info, shift);
                    sRswfStaffed2 = info.Situation != null;
                    ((RswfEndFn)RswfFn(typeof(RswfEndFn), typeof(ResortWorker), "EndService"))(info);
                }
                finally
                {
                    if (deed != null) deeds.Remove(deed);
                    info.Situation = wasSit; info.CurrentSimDescriptionID = wasCur; info.DesiredSimDescriptionID = wasWant; info.CurrentShift = wasShift;
                }
                sRswfEnd = (int[])RswfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["pass1_staffed"] = sRswfStaffed1; t["pass2_staffed"] = sRswfStaffed2;
                return t;
            }
            if (op != "read") throw new McpException("resortsparewait_force: op setup|trigger|read|undo");
            if (sRswfEnd == null) throw new McpException("resortsparewait_force: run op trigger before read");
            int[] dl = new int[kRswfSlots.Length];
            for (int i = 0; i < kRswfSlots.Length; i++) dl[i] = sRswfEnd[kRswfSlots[i]] - sRswfBase[kRswfSlots[i]];
            bool? on = ModOn("resortsparewait");
            bool spare1 = sRswfStaffed1 && sRswfCur1 != sRswfWant;
            string verdict = dl[3] > 0 ? "NOBUG" : on != true && dl[0] > 0 && spare1 ? "BROKEN"
                : on == true && dl[1] > 0 && !sRswfStaffed1 && sRswfStaffed2 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "resortsparewait force (switch " + (on == true ? "on" : "off") + "): SIMULATED, " + sRswfLot.Name + ", desired worker leaving on the lot: pass 1 "
                + (sRswfStaffed1 ? (spare1 ? "spare hired" : "desired hired") : "waited") + ", pass 2 " + (sRswfStaffed2 ? "staffed" : "unstaffed")
                + "; would " + dl[0] + ", fixed " + dl[1] + ", fallback " + dl[2] + ", errors " + dl[3] + "; verdict: " + verdict;
            res["would_30210"] = dl[0]; res["fixed_30211"] = dl[1]; res["fallback_30212"] = dl[2]; res["errors_30213"] = dl[3];
            return res;
        }
    }
}
