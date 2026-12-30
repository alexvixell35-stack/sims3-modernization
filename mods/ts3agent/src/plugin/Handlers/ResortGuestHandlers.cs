using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // resort_guest (repros resortguest-*, docs/handoff/resort-guests-1230.md). Test set-up only; lot=0x.. picks the resort (default first).
    //   setup: destroys the lot's rabbit holes (test only: one pins a lot loaded for good), then EA's VIP door group + CheckInSim + UpdateVIPCheckIn for one NPC who is not on the lot (never moved).
    //   read: check-in, VIP rooms, doors and locks. snap: keep that text. same: compare it with the kept one.
    public static partial class Handlers
    {
        static void RegisterResortGuest() { Dispatcher.Register("resort_guest", ResortGuest); }

        static ulong sRgGuest, sRgLot;
        static string sRgSnap;

        static object ResortGuest(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            string want = op == "setup" ? a.Str("lot", "") : "";
            ulong wantId = want.Length > 0 ? Convert.ToUInt64(want, 16) : (op == "setup" ? 0UL : sRgLot);
            Lot lot = null;
            foreach (object o in LotManager.AllLots) { Lot l = o as Lot; if (l != null && l.CommercialLotSubType == CommercialLotSubType.kEP10_Resort && (wantId == 0 || l.LotId == wantId)) { lot = l; break; } }
            if (lot == null || lot.ResortManager == null) throw new McpException("resort_guest: no resort lot with a manager");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { r["testOnlyRabbitHolesDestroyed"] = RgSetup(lot); sRgLot = lot.LotId; }
            else if (op != "read" && op != "snap" && op != "same") throw new McpException("resort_guest: op must be setup, read, snap or same");
            if (sRgGuest == 0) throw new McpException("resort_guest: no setup in this game process");
            string now = RgText(lot.ResortManager);
            if (op == "snap") sRgSnap = now;
            if (op == "same")
            {
                if (sRgSnap == null) throw new McpException("resort_guest same: no snap");
                r["result"] = now == sRgSnap ? "same=yes " + now : "same=no was[" + sRgSnap + "] now[" + now + "]";
            }
            else r["result"] = "lot=0x" + lot.LotId.ToString("X16") + " " + now;
            return r;
        }

        static int RgSetup(Lot lot)
        {
            ResortManager rm = lot.ResortManager;
            CommonDoor door = null;
            foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
                if (d.LockType != CommonDoor.tLock.VIPRoom && (door == null || d.ObjectId.Value < door.ObjectId.Value)) door = d;
            if (door == null) throw new McpException("resort_guest setup: no free door on the resort lot (is it paged in?)");
            Sim guest = null;
            Household active = Household.ActiveHousehold;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.Service != null || s.LotCurrent == lot) continue;
                if (s.SimDescription == null || !s.SimDescription.TeenOrAbove) continue;
                if (active == null || s.Household == null || s.Household == active || s.Household.IsSpecialHousehold) continue;
                if (guest == null || s.SimDescription.SimDescriptionId < guest.SimDescription.SimDescriptionId) guest = s;
            }
            if (guest == null) throw new McpException("resort_guest setup: no NPC teen+ off the lot");
            // test only, both arms: as ts3fixes "resort-own-free" (resort staff lane)
            Sims3.Gameplay.Abstracts.RabbitHole[] holes = lot.GetObjects<Sims3.Gameplay.Abstracts.RabbitHole>();
            foreach (Sims3.Gameplay.Abstracts.RabbitHole h in holes) h.Destroy();
            door.SetLockType(CommonDoor.tLock.VIPRoom);
            ulong group = rm.CreateNewVIPDoorGroup(0UL, door.ObjectId);
            rm.CheckInSim(guest, 7, group, new List<Sim>());
            rm.UpdateVIPCheckIn(guest, group, new List<Sim>());
            sRgGuest = guest.SimDescription.SimDescriptionId;
            return holes.Length;
        }

        static object RgField(object o, string name)
        {
            FieldInfo f = o.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f == null) throw new McpException("resort_guest: field " + name + " not found");
            return f.GetValue(o);
        }

        static string RgText(ResortManager rm)
        {
            IDictionary ins = (IDictionary)RgField(rm, "mCheckedInSims");
            string s = "guest=" + sRgGuest + " checkedin=";
            if (ins != null && ins.Contains(sRgGuest))
            {
                object c = ins[sRgGuest];
                s += "yes days=" + RgField(c, "mDaysCheckedIn") + " vip=" + RgField(c, "mAssignedVIPId");
            }
            else s += "no";
            int n = 0;
            if (rm.VIPRooms != null)
                foreach (ResortManager.VIPRoomData room in rm.VIPRooms)
                {
                    n++;
                    s += " room=" + room.GroupId + " holder=" + room.SimDescriptionId + " doors=";
                    foreach (ObjectGuid id in room.DoorIds)
                    {
                        CommonDoor d = id.ObjectFromId<CommonDoor>();
                        SimDescription owner = d == null ? null : d.LockOwner;
                        s += id.Value + (d == null ? ":gone," : ":" + d.LockType + ":" + (owner == null ? 0UL : owner.SimDescriptionId) + ",");
                    }
                }
            return s + " rooms=" + n + " closed=" + rm.Closed;
        }
    }
}
