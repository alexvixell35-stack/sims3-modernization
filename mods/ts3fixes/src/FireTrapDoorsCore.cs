using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent decisions of firetrapdoors (FireTrapDoors.cs, docs/1028), kept free of game types so the offline
    // self-test (tools/selftest/firetrapdoors) compiles it alone (with FireDoorKeepCore.cs for FdkState).
    public static class FtdCore
    {
        public const int None = 0, Wait = 1, Release = 2, Would = 3;
        // Checks in a row (kFtdTickMinutes apart) that the victim must stand outside every room of its trap before the
        // trap's doors go back: a put-back (firerescuecount) or a Sim passing a doorway is never mistaken for a move-out.
        public const int OutChecks = 2;

        // One trap at one check. outside: checks in a row the victim stood outside the trap's rooms, this one included
        // (0 = inside now). An EA bug fix with no teleport: household victims are included (CLAUDE.md household rule).
        public static int Decide(bool on, int outside)
        {
            if (outside <= 0) return None;
            if (outside < OutChecks) return Wait;
            return on ? Release : Would;
        }

        // The state one door of a released trap gets back, or null to leave it.
        //   before: the door's state just before the trap's LockDoorsInRoom; cur: now; shared: the door touches a room of a
        //   trap that still holds its Sim.
        public static FdkState DoorBack(FdkState before, FdkState cur, bool shared)
        {
            if (before == null || cur == null) return null;
            if (!cur.Bare(FdkState.Nobody)) return null;       // broken down, or changed since by the player or another script
            if (shared) return null;                           // another trapped Sim is still behind it
            if (before.Type != FdkState.Anybody) return null;  // EA locks only unlocked doors: anything else was never the trap's lock
            return before;                                     // unlocked again, its one-way room kept
        }

        // True when one of the door's rooms is in held (the rooms of traps that still hold their Sim).
        public static bool Shares(int[] doorRooms, ICollection<int> held)
        {
            if (doorRooms == null || held == null || held.Count == 0) return false;
            foreach (int r in doorRooms) if (held.Contains(r)) return true;
            return false;
        }
    }
}
