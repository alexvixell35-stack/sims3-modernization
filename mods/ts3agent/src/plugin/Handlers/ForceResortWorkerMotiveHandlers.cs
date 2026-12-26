using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;

namespace Ts3Agent
{
    // resortworkermotive_force (repro resortworkermotive-force, docs/2584): EA's ResortWorkerSituation.Working.Init and CleanUp
    // run on one NPC, the way a resort shift starts and ends. Test set-up only.
    //   setup: an NPC with no service and no work motive (or args.sim); a ResortWorkerSituation shell (no constructor, so it is
    //          not in Situation.sAllSituations and pushes no route) with Worker = that NPC, EA's Working child and EA's Init
    //          (creates RolePerformObjectService, WorkMotive = RolePerformObjectService).
    //   trigger: EA's Working.CleanUp (the hooked method) through reflection, as Situation.Exit / SetState call it.
    //   read: the worker's WorkMotive after CleanUp; verdict BROKEN (still RolePerformObjectService) / FIXED (None).
    //   restore: the worker's WorkMotive as before setup.
    public static partial class Handlers
    {
        static void RegisterForceResortWorkerMotive() { Dispatcher.Register("resortworkermotive_force", ForceResortWorkerMotive); }

        delegate void RwmfVoidFn();  // EA's protected Working.CleanUp called like Situation.Exit / SetState call it, so the swapped hook runs
        const int kRwmfWould = 14530, kRwmfFixed = 13640, kRwmfErrors = 13641;
        static Sim sRwmfSim;
        static CommodityKind sRwmfOrig;
        static ResortWorkerSituation.Working sRwmfChild;
        static bool sRwmfTriggered;
        static int[] sRwmfBase;

        static int[] RwmfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kRwmfWould) throw new McpException("ts3fixes counters missing or shorter than " + (kRwmfWould + 1) + " (is the PR build of ts3fixes loaded?)");
            return new int[] { c[kRwmfWould], c[kRwmfFixed], c[kRwmfErrors] };
        }

        static object ForceResortWorkerMotive(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                Sim w = null;
                if (a.Has("sim")) w = Util.FindSim(a, "sim");
                else
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.TeenOrAbove) continue;
                        if (s.Household == Household.ActiveHousehold || s.Service != null || s.WorkMotive != CommodityKind.None) continue;
                        if (s.Autonomy == null || s.Autonomy.Motives == null) continue;
                        w = s;
                        break;
                    }
                if (w == null) throw new McpException("resortworkermotive_force setup: no instantiated teen+ NPC with no service and WorkMotive None");
                if (w.WorkMotive != CommodityKind.None) throw new McpException("resortworkermotive_force setup: " + w.FullName + " already has WorkMotive " + w.WorkMotive);
                ResortWorkerSituation parent = (ResortWorkerSituation)FormatterServices.GetUninitializedObject(typeof(ResortWorkerSituation));
                FieldInfo worker = typeof(ServiceSituation).GetField("Worker", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (worker == null) throw new McpException("resortworkermotive_force setup: ServiceSituation.Worker not found");
                worker.SetValue(parent, w);
                sRwmfSim = w;
                sRwmfOrig = w.WorkMotive;
                sRwmfChild = new ResortWorkerSituation.Working(parent);
                sRwmfChild.Init(parent);
                sRwmfTriggered = false;
                if (w.WorkMotive != CommodityKind.RolePerformObjectService)
                    throw new McpException("resortworkermotive_force setup: EA's Working.Init left WorkMotive " + w.WorkMotive);
                sRwmfBase = RwmfCounters();
                r["sim"] = w.FullName;
                r["line"] = "resortworkermotive force setup: " + w.FullName + " WorkMotive " + w.WorkMotive + " after EA's Working.Init";
                return r;
            }
            if (sRwmfSim == null || sRwmfChild == null) throw new McpException("resortworkermotive_force: run op setup first");
            if (op == "trigger")
            {
                if (sRwmfTriggered) throw new McpException("resortworkermotive_force trigger: already triggered, run setup again");
                MethodInfo cu = typeof(ResortWorkerSituation.Working).GetMethod("CleanUp", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (cu == null) throw new McpException("resortworkermotive_force trigger: Working.CleanUp not found");
                ((RwmfVoidFn)Delegate.CreateDelegate(typeof(RwmfVoidFn), sRwmfChild, cu))();  // bind-ok: Working's own protected override (concrete); MethodInfo.Invoke on the swapped body throws TargetException
                sRwmfTriggered = true;
                r["line"] = "resortworkermotive force trigger: EA's Working.CleanUp ran for " + sRwmfSim.FullName;
                return r;
            }
            if (op == "restore")
            {
                if (!sRwmfSim.HasBeenDestroyed) sRwmfSim.WorkMotive = sRwmfOrig;
                r["line"] = "resortworkermotive force restore: " + sRwmfSim.FullName + " WorkMotive " + sRwmfSim.WorkMotive;
                sRwmfSim = null;
                sRwmfChild = null;
                return r;
            }
            if (op != "read") throw new McpException("resortworkermotive_force: op setup|trigger|read|restore");
            if (!sRwmfTriggered) throw new McpException("resortworkermotive_force read: run op trigger first");
            int[] now = RwmfCounters();
            bool? on = ModOn("resortworkermotive");
            CommodityKind m = sRwmfSim.WorkMotive;
            string verdict = m == CommodityKind.RolePerformObjectService ? "BROKEN" : m == CommodityKind.None ? "FIXED" : "NOBUG";
            r["line"] = "resortworkermotive force (switch " + (on == true ? "on" : "off") + "): " + sRwmfSim.FullName + " WorkMotive after EA's CleanUp "
                + m + "; would +" + (now[0] - sRwmfBase[0]) + ", fixed +" + (now[1] - sRwmfBase[1]) + ", errors +" + (now[2] - sRwmfBase[2]) + "; verdict: " + verdict;
            r["would"] = now[0] - sRwmfBase[0];
            r["fixed"] = now[1] - sRwmfBase[1];
            r["errors"] = now[2] - sRwmfBase[2];
            return r;
        }
    }
}
