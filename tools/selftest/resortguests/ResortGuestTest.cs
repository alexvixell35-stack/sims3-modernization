using System;
using System.Collections.Generic;
using Ts3Fixes;

static class ResortGuestTest
{
    static int sFail;
    static void Eq(string name, object got, object want) { if (!Equals(got, want)) { sFail++; Console.WriteLine("FAIL " + name + ": got " + got + " want " + want); } }

    static int Main()
    {
        // A: the door ids of our drop, with the list the staff records already use
        ResortStaffCore c = new ResortStaffCore();
        c.Out(1, new List<ulong> { 10, 11 });
        Eq("door out stays", ResortGuestCore.KeepDoor(true, c.KeepOnDispose(10)), true);
        Eq("live door is removed", ResortGuestCore.KeepDoor(true, c.KeepOnDispose(20)), false);
        Eq("switch off: EA's removal", ResortGuestCore.KeepDoor(false, c.KeepOnDispose(10)), false);
        c.In(1, true, v => true);
        Eq("door sold after the page-in is removed", ResortGuestCore.KeepDoor(true, c.KeepOnDispose(10)), false);
        // B
        // short page-in: 10 came back, 11 did not
        c.Clear(); c.Out(1, new List<ulong> { 10, 11 }); c.In(1, false, v => v == 10);
        Eq("door still to come back", ResortGuestCore.DoorOwed(new List<ulong> { 10, 11 }, c.KeepOnDispose, v => v == 10), true);
        Eq("returned door and a sold one", ResortGuestCore.DoorOwed(new List<ulong> { 10, 20 }, c.KeepOnDispose, v => v == 10), false);
        Eq("noted door that is there", ResortGuestCore.DoorOwed(new List<ulong> { 11 }, c.KeepOnDispose, v => true), false);
        Eq("refresh while out", ResortGuestCore.SkipRefresh(true, true), true);
        Eq("refresh while in", ResortGuestCore.SkipRefresh(true, false), false);
        Eq("refresh, switch off", ResortGuestCore.SkipRefresh(false, true), false);
        // C
        List<ulong> d = new List<ulong> { 1, 2, 3 };
        Eq("door remap hit", ResortGuestCore.MoveDoor(d, 2UL, 9UL), true);
        Eq("door keeps its place", string.Join(",", d), "1,9,3");
        Eq("door remap miss", ResortGuestCore.MoveDoor(d, 7UL, 8UL), false);
        Eq("miss changes nothing", string.Join(",", d), "1,9,3");
        Eq("new id already listed", ResortGuestCore.MoveDoor(d, 1UL, 9UL), true);
        Eq("listed once", string.Join(",", d), "9,3");
        Eq("remap", ResortGuestCore.MayMove(true, false), true);
        Eq("old id live at this resort", ResortGuestCore.MayMove(true, true), false);
        Eq("remap, switch off", ResortGuestCore.MayMove(false, false), false);
        // D
        Eq("whole page-in", ResortGuestCore.MayRepair(true, true), true);
        Eq("incomplete page-in", ResortGuestCore.MayRepair(true, false), false);
        Eq("repair, switch off", ResortGuestCore.MayRepair(false, true), false);
        Eq("holder checked in, with or without a body", ResortGuestCore.LockOwner(true, true), ResortGuestCore.kHolder);
        Eq("holder expired", ResortGuestCore.LockOwner(false, true), ResortGuestCore.kNobody);
        Eq("holder expired and gone", ResortGuestCore.LockOwner(false, false), ResortGuestCore.kNobody);
        Eq("holder checked in, no description", ResortGuestCore.LockOwner(true, false), ResortGuestCore.kLeave);
        Eq("expired: guests cleared", ResortGuestCore.ClearGuests(false, false), true);
        Eq("checked in: guests stay", ResortGuestCore.ClearGuests(true, false), false);
        Eq("expired household room: guests stay", ResortGuestCore.ClearGuests(false, true), false);
        // 5 = household, 6 = selected, 7 = no description (IsPlayerDesc answers true for all three); 3 and 4 = other Sims
        Predicate<ulong> player = v => v >= 5;
        Eq("NPC room", ResortGuestCore.RoomExempt(3, new List<ulong> { 4 }, player), false);
        Eq("empty room", ResortGuestCore.RoomExempt(0, null, v => true), false);
        Eq("no holder, slot 0", ResortGuestCore.RoomExempt(0, new List<ulong> { 0 }, v => true), false);
        foreach (ulong p in new ulong[] { 5, 6, 7 })
        {
            Eq("exempt holder " + p, ResortGuestCore.RoomExempt(p, null, player), true);
            Eq("exempt guest " + p, ResortGuestCore.RoomExempt(3, new List<ulong> { 4, p }, player), true);
        }
        List<ulong> r = new List<ulong> { 1, 2, 3 };
        Eq("exempt room loses no door", ResortGuestCore.Prune(r, true, v => false), 0);
        Eq("exempt list", string.Join(",", r), "1,2,3");
        Eq("missing door goes", ResortGuestCore.Prune(r, false, v => v != 2), 1);
        Eq("found doors stay", string.Join(",", r), "1,3");
        Eq("room without doors", ResortGuestCore.DropRoom(false, 0), true);
        Eq("room with a door", ResortGuestCore.DropRoom(false, 1), false);
        Eq("exempt room without doors", ResortGuestCore.DropRoom(true, 0), false);
        // F
        foreach (int[] m in new int[][] { new int[] { 0, 0 }, new int[] { 1, 0 }, new int[] { 2, 1 }, new int[] { 5, 4 } })
            Eq("missed " + m[0], ResortGuestCore.DaysToAdd(true, m[0], true, false, false), m[1]);
        Eq("days, switch off", ResortGuestCore.DaysToAdd(false, 5, true, false, false), 0);
        Eq("days, no active household", ResortGuestCore.DaysToAdd(true, 5, false, false, false), 0);
        Eq("days, active owner", ResortGuestCore.DaysToAdd(true, 5, true, true, false), 0);
        Eq("days, owner gone", ResortGuestCore.DaysToAdd(true, 5, true, false, true), 0);
        Console.WriteLine(sFail == 0 ? "PASS ResortGuestCore" : "FAIL ResortGuestCore " + sFail);
        return sFail == 0 ? 0 : 1;
    }
}
