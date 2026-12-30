using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Check-ins and VIP rooms of a resort that is out (docs/handoff/resort-guests-1230.md). Pure: no game types, selftest resortguests.
    public static class ResortGuestCore
    {
        // EA forgets a VIP door when the door is disposed; our drop is not a removal
        public static bool KeepDoor(bool on, bool ourDrop) { return on && ourDrop; }

        // EA's refresh drops every door it cannot find; with the lot out it finds none
        public static bool SkipRefresh(bool on, bool lotOut) { return on && lotOut; }

        // After a short page-in a door of the lot is still noted as our drop and not there; EA's refresh would prune it.
        public static bool DoorOwed<K>(IEnumerable<K> doors, Predicate<K> noted, Predicate<K> found)
        {
            foreach (K d in doors) if (noted(d) && !found(d)) return true;
            return false;
        }

        // An object came back under a new id. False when the old id is a live door or tower of this very resort: the reference is to that one.
        public static bool MayMove(bool on, bool oldLiveHere) { return on && !oldLiveHere; }

        public static bool MoveDoor<K>(List<K> doors, K from, K to)
        {
            int i = doors.IndexOf(from);
            if (i < 0) return false;
            if (doors.Contains(to)) doors.RemoveAt(i); else doors[i] = to;
            return true;
        }

        // After a page-in. A lost door says nothing sure about a short one, so only a whole one repairs.
        public static bool MayRepair(bool on, bool whole) { return on && whole; }

        // Whose name goes on the door locks. A holder may be checked in without a body: the check-in record decides, not the Sim in the world.
        public const int kLeave = 0, kHolder = 1, kNobody = 2;
        public static int LockOwner(bool checkedIn, bool descFound) { return !checkedIn ? kNobody : descFound ? kHolder : kLeave; }

        // Holder or guest is household, selected or of unknown scope: door ids, guest list and room stay.
        public static bool RoomExempt(ulong holder, IEnumerable<ulong> guests, Predicate<ulong> player)
        {
            if (holder != 0 && player(holder)) return true;
            if (guests != null) foreach (ulong g in guests) if (g != 0 && player(g)) return true;
            return false;
        }

        public static bool ClearGuests(bool checkedIn, bool exempt) { return !checkedIn && !exempt; }

        // door ids removed because the door is gone
        public static int Prune<K>(List<K> doors, bool exempt, Predicate<K> found)
        {
            return exempt ? 0 : doors.RemoveAll(d => !found(d));
        }

        // Missed daily updates: the page-in runs EA's once and that counts one day, so an inactive owner's counter gets the others.
        public static int DaysToAdd(bool on, int missed, bool activeKnown, bool ownerActive, bool ownerGone)
        {
            return on && activeKnown && !ownerActive && !ownerGone && missed > 1 ? missed - 1 : 0;
        }

        public static bool DropRoom(bool exempt, int doorsLeft) { return !exempt && doorsLeft == 0; }
    }
}
