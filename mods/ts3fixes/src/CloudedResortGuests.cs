using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // cloudedresortguests (kCloudedResortGuests, on): EA keys check-ins by Sim id, but VIP rooms and assigned towers by object id.
    // Both survive the resort going out and coming back. docs/handoff/resort-guests-1230.md
    public static partial class Fixes
    {
        static int sRgKept, sRgRefresh, sRgMoved, sRgLocks, sRgPruned, sRgDays;

        static bool RgOn() { return ShortcutOn("cloudedresortguests"); }

        static void RgReset() { sRgKept = sRgRefresh = sRgMoved = sRgLocks = sRgPruned = sRgDays = 0; }

        static void ApplyCloudedResortGuests()
        {
            Patch(typeof(ResortManager), "RemoveDoorFromVIPRoom", new Type[] { typeof(ObjectGuid) }, typeof(RgDoorHook), "RemoveHook", "RemoveOrig");
        }

        /// VipRefreshHook (VipRoomRefresh.cs) asks first: true = the lot is out or a door of it is still to come back, the rooms
        // stay as they are; RgPageIn does the repair at the next whole page-in, and EA's next refresh runs once the doors are there
        static bool RgSkipRefresh(ResortManager rm)
        {
            Lot lot = sRzOwner == null || rm == null ? null : sRzOwner.GetValue(rm) as Lot;
            bool owed = false;
            if (rm != null && rm.VIPRooms != null)
                foreach (ResortManager.VIPRoomData room in rm.VIPRooms)
                    if (room != null && room.DoorIds != null)
                        owed |= ResortGuestCore.DoorOwed(room.DoorIds, d => sRsf.KeepOnDispose(d.Value), d => d.ObjectFromId<CommonDoor>() != null);
            if (!ResortGuestCore.SkipRefresh(RgOn(), CbOut(lot) || owed)) return false;
            if (++sRgRefresh <= 20) CbDiag("resortguests: refresh skipped lot=0x" + lot.LotId.ToString("X16") + " rooms=" + rm.VIPRooms.Count);
            return true;
        }

        // a collision pair of a page-in (RsfMove): door ids of the VIP rooms and assigned towers follow the object's new id
        static void RgMove(ulong from, ulong to)
        {
            if (!RgOn()) return;
            try
            {
                ObjectGuid old = new ObjectGuid(from), now = new ObjectGuid(to);
                GameObject live = GameObject.GetObject(old);
                Lot liveLot = live is CommonDoor || live is RabbitHole ? live.LotCurrent : null;
                foreach (object o in LotManager.AllLots)
                {
                    Lot lot = o as Lot;
                    ResortManager rm = lot == null ? null : lot.ResortManager;
                    if (rm == null || !ResortGuestCore.MayMove(true, liveLot == lot)) continue;
                    int n = 0;
                    if (rm.VIPRooms != null)
                        foreach (ResortManager.VIPRoomData room in rm.VIPRooms)
                            if (room != null && room.DoorIds != null && ResortGuestCore.MoveDoor(room.DoorIds, old, now)) n++;
                    n += RgMoveTowers(rm, old, now);
                    if (n == 0) continue;
                    sRgMoved += n;
                    DiagLine("resortguests: moved 0x" + from.ToString("X16") + " -> 0x" + to.ToString("X16") + " lot=0x" + lot.LotId.ToString("X16") + " refs=" + n);
                }
            }
            catch (Exception x) { DiagLine("resortguests: move 0x" + from.ToString("X16") + " threw " + x.GetType().Name); }
        }

        static int RgMoveTowers(ResortManager rm, ObjectGuid old, ObjectGuid now)
        {
            IDictionary all = sRzChecked == null ? null : sRzChecked.GetValue(rm) as IDictionary;
            if (all == null) return 0;
            int n = 0;
            foreach (object info in all.Values)   // CheckinInformation, a private class
            {
                FieldInfo f = info == null ? null : info.GetType().GetField("mAssignedTower", BindingFlags.Instance | BindingFlags.NonPublic);
                if (f == null || !old.Equals(f.GetValue(info))) continue;
                f.SetValue(info, now);
                n++;
            }
            return n;
        }

        // after a page-in (RsfPageIn): the locks follow the check-ins of now, a guest may have left while the lot was out;
        // doors that did not come back leave their room, except a room of a household, selected or unknown-scope Sim
        static void RgPageIn(ulong id, bool whole)
        {
            if (!ResortGuestCore.MayRepair(RgOn(), whole)) return;
            try
            {
                Lot lot = LotManager.GetLot(id);
                ResortManager rm = lot == null ? null : lot.ResortManager;
                IDictionary checkedIn = rm == null || sRzChecked == null ? null : sRzChecked.GetValue(rm) as IDictionary;
                if (checkedIn == null || rm.VIPRooms == null) return;   // check-ins not readable: nothing is changed
                foreach (ResortManager.VIPRoomData room in rm.VIPRooms.ToArray())
                {
                    if (room == null || room.DoorIds == null) continue;
                    ulong holder = room.SimDescriptionId;
                    bool here = holder != 0 && checkedIn.Contains(holder);
                    SimDescription desc = here ? SimDescription.Find(holder) : null;
                    bool exempt = ResortGuestCore.RoomExempt(holder, room.GuestIds, v => IsPlayerDesc(SimDescription.Find(v)));
                    if (ResortGuestCore.ClearGuests(here, exempt)) room.ClearGuestList();
                    if (ResortGuestCore.LockOwner(here, desc != null) != ResortGuestCore.kLeave)
                        foreach (ObjectGuid d in room.DoorIds.ToArray())
                        {
                            CommonDoor door = d.ObjectFromId<CommonDoor>();
                            if (door == null) continue;
                            try { door.SetLockTypeAndOwner(CommonDoor.tLock.VIPRoom, desc); sRgLocks++; }   // desc is null when the holder is not checked in
                            catch (Exception x) { DiagLine("resortguests: lock door=0x" + d.Value.ToString("X16") + " lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
                        }
                    int gone = ResortGuestCore.Prune(room.DoorIds, exempt, d => d.ObjectFromId<CommonDoor>() != null);
                    sRgPruned += gone;
                    bool drop = ResortGuestCore.DropRoom(exempt, room.DoorIds.Count);
                    if (drop) rm.VIPRooms.Remove(room);
                    CbDiag("resortguests: page-in lot=0x" + id.ToString("X16") + " room=" + room.GroupId + " holder-in=" + here + " exempt=" + exempt
                        + " doors=" + room.DoorIds.Count + " gone=" + gone + (drop ? " room removed" : ""));
                }
            }
            catch (Exception x) { DiagLine("resortguests: page-in lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
        }

        static readonly FieldInfo sRgDaysField = typeof(ResortManager).GetField("mDaysSinceUpdatePerHousehold", BindingFlags.Instance | BindingFlags.NonPublic);

        // RzCatchUp, before its one DoUpdate: EA's day counter of each inactive owner, which EA holds at its own limit
        static void RgMissedDays(ResortManager rm, int missed)
        {
            try
            {
                Household act = Household.ActiveHousehold;
                IDictionary days = sRgDaysField == null ? null : sRgDaysField.GetValue(rm) as IDictionary;
                if (days == null) return;
                foreach (DictionaryEntry e in days)
                {
                    Household hh = e.Key as Household;
                    int add = ResortGuestCore.DaysToAdd(RgOn(), missed, act != null, hh == act, hh == null || hh.HasBeenDestroyed);
                    FieldInfo f = add == 0 || e.Value == null ? null : e.Value.GetType().GetField("DaysSinceUpdate");
                    if (f == null) continue;
                    f.SetValue(e.Value, (int)f.GetValue(e.Value) + add);
                    sRgDays += add;
                }
            }
            catch (Exception x) { DiagLine("resortguests: missed days threw " + x.GetType().Name); }
        }

        static string RgCounts()
        {
            return "resortguests: on=" + RgOn() + " doors-kept " + sRgKept + " refresh-skipped " + sRgRefresh + " moved " + sRgMoved + " locks " + sRgLocks + " pruned " + sRgPruned + " days " + sRgDays;
        }

        public class RgDoorHook
        {
            public void RemoveHook(ObjectGuid doorId)
            {
                if (!ResortGuestCore.KeepDoor(RgOn(), sRsf.KeepOnDispose(doorId.Value))) { RemoveOrig(doorId); return; }
                if (++sRgKept <= 20) CbDiag("resortguests: kept door=0x" + doorId.Value.ToString("X16"));
            }
            public void RemoveOrig(ObjectGuid doorId) { } // receives ResortManager.RemoveDoorFromVIPRoom's original body
        }
    }
}
