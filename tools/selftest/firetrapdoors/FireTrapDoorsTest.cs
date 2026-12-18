using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of FtdCore (firetrapdoors, docs/1028).
static class FireTrapDoorsTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // Decide(on, outside)
        Check(FtdCore.Decide(true, FtdCore.OutChecks) == FtdCore.Release, "on: out of the trap on two checks, released");
        Check(FtdCore.Decide(true, FtdCore.OutChecks + 3) == FtdCore.Release, "on: out longer, released");
        Check(FtdCore.Decide(false, FtdCore.OutChecks) == FtdCore.Would, "off: only counted (EA keeps the doors locked)");
        foreach (bool on in new bool[] { false, true })
        {
            string a = on ? "on" : "off";
            Check(FtdCore.Decide(on, 0) == FtdCore.None, a + ": the Sim is in its trap, nothing to do");
            Check(FtdCore.Decide(on, 1) == FtdCore.Wait, a + ": out on one check only (put back, passing), wait");
            Check(FtdCore.Decide(on, -1) == FtdCore.None, a + ": bad count, nothing to do");
        }

        // DoorBack(before, cur, shared)
        FdkState bareN = new FdkState(FdkState.Nobody, null, FdkState.NoRoom), bareA = new FdkState(FdkState.Anybody, null, FdkState.NoRoom);
        FdkState oneWay = new FdkState(FdkState.Anybody, null, 5), owner = new FdkState(FdkState.Nobody, new object(), FdkState.NoRoom);
        FdkState hh = new FdkState(2, new object(), FdkState.NoRoom), pets = new FdkState(4, null, FdkState.NoRoom);
        Check(FtdCore.DoorBack(bareA, bareN, false) == bareA, "the trap's lock goes back to unlocked");
        Check(FtdCore.DoorBack(oneWay, bareN, false) == oneWay, "a one-way door gets its room back");
        Check(FtdCore.DoorBack(bareA, bareN, true) == null, "another trapped Sim behind it: kept");
        Check(FtdCore.DoorBack(bareA, bareA, false) == null, "broken down by a firefighter: not touched");
        Check(FtdCore.DoorBack(bareA, hh, false) == null, "the player locked it since: not touched");
        Check(FtdCore.DoorBack(bareA, owner, false) == null, "the player's own Nobody lock (with owner): not touched");
        Check(FtdCore.DoorBack(bareA, pets, false) == null, "a pets lock set since: not touched");
        Check(FtdCore.DoorBack(bareN, bareN, false) == null, "locked before the trap: never the trap's lock");
        Check(FtdCore.DoorBack(hh, bareN, false) == null, "a player lock before the trap: never lifted");
        Check(FtdCore.DoorBack(null, bareN, false) == null, "no record");
        Check(FtdCore.DoorBack(bareA, null, false) == null, "no current state");

        // Shares(doorRooms, held)
        List<int> held = new List<int> { 4, 7 };
        Check(FtdCore.Shares(new int[] { 0, 7 }, held), "front door of a held room");
        Check(!FtdCore.Shares(new int[] { 0, 5 }, held), "a door of other rooms");
        Check(!FtdCore.Shares(new int[] { 4 }, new List<int>()), "no held trap");
        Check(!FtdCore.Shares(null, held), "no room list");
        Check(!FtdCore.Shares(new int[] { 4 }, null), "no held list");

        Console.WriteLine("firetrapdoors selftest: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
