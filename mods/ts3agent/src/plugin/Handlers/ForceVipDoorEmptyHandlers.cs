using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // vipdoorempty_force (repro vipdoorempty-force, docs/2806): ResortFrontDesk.AskToCheckIn.Run's VIP tail on a VIP room whose
    // only door id is stale. Everything runs on a ResortManager of our own that no lot holds (EA's constructor only reads the
    // lot's towers), so no resort, door, booking or money in the world is touched.
    //   {op: "setup"}   picks a human Sim (NPCs first) and makes the detached manager with one VIP room whose door id names
    //                   no object (as after a VIP door got an ordinary lock and was deleted).
    //   {op: "trigger"} EA's own calls in Run's order on this task: UpdateVIPCheckIn(sim, group, null) (makes the Sim the owner,
    //                   drops the dead id, keeps the room), then FindVIPRoomData(group) and, when it is not null, DoorIds[0]
    //                   (the read that throws in Run). The counters are taken right before.
    //   {op: "read"}    line "vipdoorempty force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = the read threw (would up); FIXED = FindVIPRoomData answered null, nothing threw (fixed up).
    //   {op: "undo"}    drops the detached manager.
    public static partial class Handlers
    {
        static void RegisterForceVipDoorEmpty() { Dispatcher.Register("vipdoorempty_force", ForceVipDoorEmpty); }

        static Sim sVdfSim;
        static ResortManager sVdfRm;
        static ulong sVdfGroup;
        static bool sVdfThrew, sVdfNull, sVdfRan;
        static int sVdfDoorsAfter;
        static int[] sVdfBase, sVdfAfter;
        const int kVdfWould = 30160, kVdfFixed = 30161, kVdfErr = 30162;

        static int[] VdfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kVdfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool VdfHuman(Sim s) { return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman && s.LotCurrent != null; }

        static object ForceVipDoorEmpty(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sVdfRm != null; sVdfRm = null; sVdfRan = false; Dictionary<string, object> u = Util.Obj(); u["manager_dropped"] = had; return u; }
            if (op == "setup")
            {
                sVdfSim = null;
                for (int pass = 0; pass < 2 && sVdfSim == null; pass++)  // pass 0: NPCs only
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (VdfHuman(s) && (pass == 1 || (!s.IsSelectable && s.Household != Household.ActiveHousehold))) { sVdfSim = s; break; }
                if (sVdfSim == null) throw new McpException("vipdoorempty_force: no instantiated human Sim on a lot");
                sVdfRm = new ResortManager(sVdfSim.LotCurrent);
                ResortManager.VIPRoomData room = new ResortManager.VIPRoomData(0uL, ObjectGuid.InvalidObjectGuid);
                sVdfRm.VIPRooms.Add(room);
                sVdfGroup = room.GroupId;
                sVdfRan = false;
                sVdfBase = (int[])VdfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sVdfSim.FullName; r["lot"] = sVdfSim.LotCurrent.Name; r["doors_before"] = room.DoorIds.Count;
                return r;
            }
            if (sVdfRm == null || sVdfSim == null) throw new McpException("vipdoorempty_force: run op setup first");
            if (op == "trigger")
            {
                sVdfThrew = false; sVdfNull = false;
                sVdfBase = (int[])VdfCounters().Clone();  // deltas of these synchronous calls only
                sVdfRm.UpdateVIPCheckIn(sVdfSim, sVdfGroup, null);
                ResortManager.VIPRoomData d = sVdfRm.FindVIPRoomData(sVdfGroup);
                sVdfNull = d == null;
                if (d != null)
                {
                    try { ObjectGuid first = d.DoorIds[0]; if (first == ObjectGuid.InvalidObjectGuid) { } }
                    catch (ArgumentOutOfRangeException) { sVdfThrew = true; }
                }
                ResortManager.VIPRoomData kept = null;
                foreach (ResortManager.VIPRoomData v in sVdfRm.VIPRooms) if (v.GroupId == sVdfGroup) kept = v;
                sVdfDoorsAfter = kept == null ? -1 : kept.DoorIds.Count;
                sVdfAfter = (int[])VdfCounters().Clone();
                sVdfRan = true;
                Dictionary<string, object> t = Util.Obj();
                t["room_data_null"] = sVdfNull; t["threw"] = sVdfThrew; t["doors_after"] = sVdfDoorsAfter; t["room_kept"] = kept != null;
                return t;
            }
            if (op != "read") throw new McpException("vipdoorempty_force: op setup|trigger|read|undo");
            if (!sVdfRan) throw new McpException("vipdoorempty_force: run op trigger before read");
            int would = sVdfAfter[kVdfWould] - sVdfBase[kVdfWould], fix = sVdfAfter[kVdfFixed] - sVdfBase[kVdfFixed], err = sVdfAfter[kVdfErr] - sVdfBase[kVdfErr];
            bool? on = ModOn("vipdoorempty");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 && sVdfThrew ? "BROKEN" : fix > 0 && would == 0 && sVdfNull && !sVdfThrew ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "vipdoorempty force (switch " + (on == true ? "on" : "off") + "): VIP check-in tail for " + sVdfSim.FullName
                + " on a room with one dead door id: doors left " + sVdfDoorsAfter + ", room data null " + sVdfNull + ", DoorIds[0] threw " + sVdfThrew
                + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_30160"] = would; res["fixed_30161"] = fix; res["errors_30162"] = err;
            return res;
        }
    }
}
