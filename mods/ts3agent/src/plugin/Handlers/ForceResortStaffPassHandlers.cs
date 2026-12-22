using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // resortstaffpass_force (repro resortstaffpass-force, docs/2800): EA's resort staffing pass ends in
    // ResortWorker.ValidateWorkersInternal(removeOld: false), one SimDescription.Find per staffed resort object in the world.
    //   {op: "trigger"} calls EA's ValidateWorkersInternal(false) on every resort worker service (ResortWorker and
    //                   ResortWorkerBar) `times` times (default 3), with each staffed object's desired worker id taken
    //                   before and after (the staffing result). The counters are taken right before.
    //   {op: "read"}    line "resortstaffpass force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the calls' deltas.
    //                   BROKEN = would up (every lookup a household walk); FIXED = saved up; both need the same desired ids
    //                   before and after a call that hired nobody, and errors 0.
    public static partial class Handlers
    {
        static void RegisterForceResortStaffPass() { Dispatcher.Register("resortstaffpass_force", ForceResortStaffPass); }

        const int kRspfSaved = 30100, kRspfWould = 30101, kRspfErr = 30102;
        static int[] sRspfBase, sRspfAfter;
        static int sRspfServices, sRspfObjects, sRspfCalls, sRspfChanged;

        static int[] RspfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kRspfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Dictionary<ObjectGuid, ulong> RspfDesired(ResortWorker w, FieldInfo f)
        {
            Dictionary<ObjectGuid, ulong> d = new Dictionary<ObjectGuid, ulong>();
            Dictionary<ObjectGuid, ResortWorker.WorkerInfo> infos = f.GetValue(w) as Dictionary<ObjectGuid, ResortWorker.WorkerInfo>;
            if (infos != null) foreach (KeyValuePair<ObjectGuid, ResortWorker.WorkerInfo> kv in infos) d[kv.Key] = kv.Value.DesiredSimDescriptionID;
            return d;
        }

        static object ForceResortStaffPass(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "trigger")
            {
                FieldInfo f = typeof(ResortWorker).GetField("mWorkerInfo", BindingFlags.Instance | BindingFlags.NonPublic);
                if (f == null) throw new McpException("resortstaffpass_force: ResortWorker.mWorkerInfo not found");
                List<ResortWorker> ws = new List<ResortWorker>();
                foreach (Service s in Services.AllServices) { ResortWorker w = s as ResortWorker; if (w != null) ws.Add(w); }
                if (ws.Count == 0) throw new McpException("resortstaffpass_force: no resort worker service (needs Island Paradise and a world with resorts)");
                int times = (int)a.Long("times", 3);
                if (times < 1 || times > 50) throw new McpException("times must be 1..50");
                sRspfServices = ws.Count; sRspfObjects = sRspfCalls = sRspfChanged = 0;
                sRspfBase = (int[])RspfCounters().Clone();
                foreach (ResortWorker w in ws)
                {
                    sRspfObjects += RspfDesired(w, f).Count;
                    for (int i = 0; i < times; i++)
                    {
                        Dictionary<ObjectGuid, ulong> before = RspfDesired(w, f);
                        w.ValidateWorkersInternal(false);
                        sRspfCalls++;
                        foreach (KeyValuePair<ObjectGuid, ulong> kv in RspfDesired(w, f))
                        {
                            ulong b;
                            if (!before.TryGetValue(kv.Key, out b) || b != kv.Value) sRspfChanged++;
                        }
                    }
                }
                sRspfAfter = (int[])RspfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["services"] = sRspfServices; t["objects"] = sRspfObjects; t["calls"] = sRspfCalls; t["desired_changed"] = sRspfChanged;
                return t;
            }
            if (op != "read") throw new McpException("resortstaffpass_force: op trigger|read");
            if (sRspfAfter == null) throw new McpException("resortstaffpass_force: run op trigger before read");
            int saved = sRspfAfter[kRspfSaved] - sRspfBase[kRspfSaved], would = sRspfAfter[kRspfWould] - sRspfBase[kRspfWould], err = sRspfAfter[kRspfErr] - sRspfBase[kRspfErr];
            bool? on = ModOn("resortstaffpass");
            string verdict = err > 0 ? "NOBUG" : would > 0 && saved == 0 ? "BROKEN" : saved > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "resortstaffpass force (switch " + (on == true ? "on" : "off") + "): " + sRspfCalls + " calls of EA's ValidateWorkersInternal(false) over "
                + sRspfServices + " resort services, " + sRspfObjects + " staffed objects; desired workers changed " + sRspfChanged + "; Find calls saved " + saved
                + ", would save " + would + ", errors " + err + "; verdict: " + verdict;
            res["saved_30100"] = saved; res["would_30101"] = would; res["errors_30102"] = err; res["desired_changed"] = sRspfChanged;
            return res;
        }
    }
}
