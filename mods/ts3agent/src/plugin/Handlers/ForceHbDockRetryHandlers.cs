using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Island;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // hbdockretry_force (repro hbdockretry-force, docs/2652): EA's Gangway.EnableDockingFootprint gives up after one look when a
    // Sim stands on the docking footprint. SIMULATED: nobody is placed or pushed and the boat never moves.
    //   {op: "trigger"} calls EA's EnableDockingFootprint(true) of a port gangway with a docked houseboat, as Houseboat.LeavePort
    //                   does, in a task of its own (the hook waits). The boat's autopilot list holds one entry for the call (EA's
    //                   sign of a boat without a driver). The game's footprint query answers for this gangway: nobody to push, then
    //                   the active Sim still on it, and from the retry on nobody again. Query, list and footprint are put back.
    //   {op: "read"}    line "hbdockretry force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //                   BROKEN = EA's single try failed (would up); FIXED = a retry got the footprint (left up).
    //   {op: "undo"}    puts query, autopilot list and footprint back if the call never ended.
    public static partial class Handlers
    {
        static void RegisterForceHbDockRetry() { Dispatcher.Register("hbdockretry_force", ForceHbDockRetry); }

        static Houseboat sHdfBoat;
        static Gangway sHdfPort;
        static int[] sHdfBase;
        static HdfQuery sHdfQuery;
        static string sHdfWhat;
        static bool sHdfOk;
        const BindingFlags kHdfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const uint kHdfFootprint = 1263281558u; // the gangway's docking footprint (EA's Gangway.EnableDockingFootprint)
        const int kHdfDocked = 28720, kHdfLeft = 28721, kHdfWould = 28722, kHdfErr = 28723, kHdfGaveUp = 28724, kHdfRetries = 28727;

        // The game's object query; only the footprint questions about one gangway get prepared answers.
        class HdfQuery : IQueries
        {
            internal IQueries Real;
            readonly ObjectGuid mPort;
            readonly Sim mBlocker;
            int mAsked;
            internal HdfQuery(ObjectGuid port, Sim blocker) { mPort = port; mBlocker = blocker; }
            public uint CountObjects(Type type) { return Real.CountObjects(type); }
            public uint CountObjects(Type type, ulong lotId, int roomId) { return Real.CountObjects(type, lotId, roomId); }
            public uint CountObjects(Type type, Vector3 center, float radius) { return Real.CountObjects(type, center, radius); }
            public uint CountGlobalObjects(Type type) { return Real.CountGlobalObjects(type); }
            public Array GetObjects(Type type) { return Real.GetObjects(type); }
            public Array GetObjects(Type type, ulong lotId, int roomId) { return Real.GetObjects(type, lotId, roomId); }
            public Array GetObjects(Type type, Vector3 center, float radius) { return Real.GetObjects(type, center, radius); }
            public Array GetGlobalObjects(Type type) { return Real.GetGlobalObjects(type); }
            public Array GetObjectsIntersectingObject(Type type, ObjectGuid objId) { return Real.GetObjectsIntersectingObject(type, objId); }
            public Array GetSimsIntersectingFootprint(Type type, ObjectGuid objId, uint footprintNameHash, float simRadius)
            {
                if (objId != mPort || footprintNameHash != kHdfFootprint) return Real.GetSimsIntersectingFootprint(type, objId, footprintNameHash, simRadius);
                return ++mAsked == 2 ? new Sim[] { mBlocker } : new Sim[0];  // 1 = EA's push, 2 = EA's look after it, later = the retry
            }
        }

        static FieldInfo HdfQueryField() { return typeof(Sims3.SimIFace.Queries).GetField("Instance", kHdfAll); }

        static void HdfQueryBack()
        {
            if (sHdfQuery != null && HdfQueryField().GetValue(null) == sHdfQuery) HdfQueryField().SetValue(null, sHdfQuery.Real);
            sHdfQuery = null;
        }

        static int[] HdfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kHdfRetries) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void HdfBack()
        {
            HdfQueryBack();
            if (sHdfBoat != null && !sHdfBoat.HasBeenDestroyed) typeof(Houseboat).GetField("mAutopilotRoutes", kHdfAll).SetValue(sHdfBoat, null);
            if (sHdfPort != null && !sHdfPort.HasBeenDestroyed) sHdfPort.DisableDockingFootprint();  // as LeavePort ends
            sHdfBoat = null; sHdfPort = null;
        }

        static void HdfCall()
        {
            try
            {
                Sim[] blockers;
                sHdfOk = sHdfPort.EnableDockingFootprint(true, out blockers);
                sHdfWhat = "done";
            }
            catch (Exception e) { sHdfWhat = "stopped with " + e.GetType().Name; }
            finally { HdfBack(); }
        }

        static object ForceHbDockRetry(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sHdfBoat != null; HdfBack(); Dictionary<string, object> u = Util.Obj(); u["cut_short"] = had; return u; }
            if (op == "trigger")
            {
                HdfBack();
                Sim blocker = Sim.ActiveActor;
                if (blocker == null) throw new McpException("hbdockretry_force: no active Sim");
                foreach (Houseboat hb in Sims3.Gameplay.Queries.GetObjects<Houseboat>())
                    if (hb != null && !hb.HasBeenDestroyed && hb.CurrentStatus == Houseboat.Status.Docked && !hb.IsAutopiloting && hb.GetPortGangway() != null && hb.GetPortGangway().GetHouseboat() == hb)
                    { sHdfBoat = hb; sHdfPort = hb.GetPortGangway(); break; }
                if (sHdfBoat == null) throw new McpException("hbdockretry_force: no houseboat docked at a port (Isla Paradiso needed)");
                FieldInfo routes = typeof(Houseboat).GetField("mAutopilotRoutes", kHdfAll);
                IList list = (IList)Activator.CreateInstance(routes.FieldType);
                list.Add(Activator.CreateInstance(typeof(Houseboat).GetNestedType("AutopilotReturnToPort", kHdfAll), true));
                sHdfBase = (int[])HdfCounters().Clone();
                sHdfWhat = "still waiting"; sHdfOk = false;
                routes.SetValue(sHdfBoat, list);  // only the list: EA's autopilot task is not started
                HdfQuery q = new HdfQuery(sHdfPort.ObjectId, blocker);
                q.Real = (IQueries)HdfQueryField().GetValue(null);
                Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { sHdfQuery = q; HdfQueryField().SetValue(null, q); HdfCall(); }));
                Dictionary<string, object> t = Util.Obj(); t["called"] = true; return t;
            }
            if (op != "read") throw new McpException("hbdockretry_force: op trigger|read|undo");
            if (sHdfBase == null) throw new McpException("hbdockretry_force: run op trigger first");
            int[] c = HdfCounters();
            int would = c[kHdfWould] - sHdfBase[kHdfWould], left = c[kHdfLeft] - sHdfBase[kHdfLeft] + c[kHdfDocked] - sHdfBase[kHdfDocked];
            int err = c[kHdfErr] - sHdfBase[kHdfErr], gaveUp = c[kHdfGaveUp] - sHdfBase[kHdfGaveUp], tries = c[kHdfRetries] - sHdfBase[kHdfRetries];
            bool? sw = ModOn("hbdockretry");
            bool done = sHdfWhat == "done";
            string verdict = !done || err > 0 ? "NOBUG" : !sHdfOk && would > 0 && left == 0 && tries == 0 ? "BROKEN" : sHdfOk && left > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "hbdockretry force (switch " + (sw == true ? "on" : "off") + "): SIMULATED, a Sim on the footprint at the first look, call " + sHdfWhat + ", boat may dock or leave " + sHdfOk
                + "; would " + would + ", cleared after retry " + left + ", retries " + tries + ", gave up " + gaveUp + ", errors " + err + "; verdict: " + verdict;
            res["would_28722"] = would; res["fixed_28720_28721"] = left; res["errors_28723"] = err;
            return res;
        }
    }
}
