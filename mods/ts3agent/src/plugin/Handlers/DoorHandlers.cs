using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // doors (read only; docs/546 §8): every door on the active household's lot (or {"lot":"<lot id>"}) with its lock type
    // (CommonDoor.tLock: Anybody, Pets, ...), position, level and the room on each side (World.GetRoomId 0.6 m in front and
    // behind), lock owner (name, still a resident), owner-list size and gone ids, hidden sides, NPC door. Pet routes failed with DestinationPortalLocked on the Lionheart lot (phase-20261114-0117): which doors.
    public static partial class Handlers
    {
        static void RegisterDoors() { Dispatcher.Register("doors", Doors); Dispatcher.Register("tomb_door_lock", TombDoorLock); }

        static object Doors(Args a)
        {
            Lot lot = null;
            if (a.Has("lot")) lot = LotManager.GetLot(a.ULong("lot"));
            else if (Household.ActiveHousehold != null) lot = Household.ActiveHousehold.LotHome;
            Dictionary<string, object> r = Util.Obj();
            if (lot == null) { r["error"] = "no lot"; return r; }
            r["lot"] = lot.Name;
            r["household"] = lot.Household == null ? "none" : lot.Household.Name;
            List<object> list = new List<object>();
            Dictionary<string, object> byLock = Util.Obj();
            foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
            {
                if (d == null) continue;
                Dictionary<string, object> o = Util.Obj();
                Vector3 p = d.Position, f = d.ForwardVector;
                o["type"] = d.GetType().Name;
                o["lock"] = d.LockType.ToString();
                o["pos"] = Util.Round(p.x) + "," + Util.Round(p.y) + "," + Util.Round(p.z);
                o["level"] = d.Level;
                int ra = World.GetRoomId(p + f * 0.6f), rb = World.GetRoomId(p - f * 0.6f);
                o["rooms"] = ra + "/" + rb;
                // docs/582 B4 §1 / spawn-slot lead: who the lock is for, whether that owner still lives here, hidden sides
                SimDescription owner = d.LockOwner;
                if (owner != null)
                {
                    o["owner"] = owner.FullName;
                    o["owner_resident"] = lot.Household != null && owner.Household == lot.Household;
                    o["owner_household"] = owner.Household == null ? "none" : owner.Household.Name;
                }
                if (d.LockType == CommonDoor.tLock.OwnerList)
                {
                    System.Reflection.FieldInfo fl = typeof(CommonDoor).GetField("mOwnerList", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    List<ulong> ids = fl == null ? null : fl.GetValue(d) as List<ulong>;
                    int gone = 0;
                    if (ids != null) foreach (ulong id in ids) { SimDescription sd = SimDescription.Find(id); if (sd == null || lot.Household == null || sd.Household != lot.Household) gone++; }
                    o["owner_list"] = ids == null ? -1 : ids.Count;
                    o["owner_list_gone"] = gone;
                }
                if (lot.IsRoomHidden(ra) || lot.IsRoomHidden(rb)) o["hidden"] = (lot.IsRoomHidden(ra) ? ra + " " : "") + (lot.IsRoomHidden(rb) ? rb.ToString() : "");
                Door door = d as Door;
                if (door != null && door.IsNPCDoor) o["npc_door"] = true;
                list.Add(o);
                string k = d.LockType.ToString();
                byLock[k] = (byLock.ContainsKey(k) ? (int)byLock[k] : 0) + 1;
            }
            r["by_lock"] = byLock;
            r["doors"] = list;
            return r;
        }
        // tomb_door_lock {lot: "<hex lot id>"} (test-only, docs/370 §217.7 forced repro): EA's CommonDoor.OnLockChanged fires the
        // one-shot "ep1DoorUnlockLock" (FNV32 0xD1E6729E, slot FXJoint_0 0x318A282C) when a tomb-room door with a locked geostate
        // turns locked; that native effect is what a re-cloud page-in came back unslotted. Each tomb-room door on the lot with an
        // Anybody/Nobody lock goes through Nobody (effect fires) and back to its own lock, so the lot ends as it was. Refused on a
        // household lot, the selected Sim's lot or with no active household (unknown scope).
        static object TombDoorLock(Args a)
        {
            Dictionary<string, object> r = Util.Obj();
            string hex = a.Str("lot", "");
            if (hex.StartsWith("0x") || hex.StartsWith("0X")) hex = hex.Substring(2);
            ulong id;
            if (!ulong.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out id)) { r["error"] = "bad lot id"; return r; }
            Lot lot = LotManager.GetLot(id);
            if (lot == null) { r["error"] = "no lot"; return r; }
            Sims3.Gameplay.Actors.Sim sel = Sims3.Gameplay.Core.PlumbBob.SelectedActor;
            if (Household.ActiveHousehold == null || sel == null) { r["error"] = "refused: unknown scope"; return r; }
            if (lot.Household != null || lot == Household.ActiveHousehold.LotHome || sel.LotCurrent == lot) { r["error"] = "refused: household or selected-Sim lot"; return r; }
            int doors = 0, tomb = 0, fired = 0, skipped = 0;
            foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
            {
                if (d == null) continue;
                doors++;
                if (!Sims3.Gameplay.Controllers.TombRoomManager.IsObjectInATombRoom(d)) continue;
                tomb++;
                CommonDoor.tLock prev = d.LockType;
                if (prev != CommonDoor.tLock.Anybody && prev != CommonDoor.tLock.Nobody) { skipped++; continue; }
                if (prev == CommonDoor.tLock.Nobody) d.SetLockType(CommonDoor.tLock.Anybody);
                d.SetLockType(CommonDoor.tLock.Nobody);   // turns locked: the effect fires (when the door has a locked geostate)
                if (prev == CommonDoor.tLock.Anybody) d.SetLockType(CommonDoor.tLock.Anybody);
                fired++;
            }
            r["lot"] = "0x" + id.ToString("X16");
            r["doors"] = doors;
            r["tomb_doors"] = tomb;
            r["skipped"] = skipped;
            r["summary"] = "tomb_door_lock lot=0x" + id.ToString("X16") + " doors=" + doors + " tomb=" + tomb + " locked=" + fired + " skipped=" + skipped;
            return r;
        }
    }
}
