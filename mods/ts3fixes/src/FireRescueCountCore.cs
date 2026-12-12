using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent decisions of firerescuecount (FireRescueCount.cs, docs/2001), kept free of game types so the offline
    // self-test (tools/selftest/firerescuecount) compiles it alone.
    public static class FrcCore
    {
        public const int None = 0, PutBack = 1, Would = 2;

        // A Sim the firefighter job trapped in a room (FireFightingJob.SetupTask(TrappedSims)) after something moved it:
        // the reset EA's own SetupTask requests, EA's stuck check, a mod's reset. EA's reset placement
        // (Sim.AttemptToPutInSafeLocation) moves a Sim out of any room it cannot route out of, which is exactly the room
        // SetupTask locked for every Sim (CommonDoor.tLock.Nobody), yet the job keeps its "free N Sims" task and the
        // situation keeps it TrappedInRoom: the count names a Sim who is no longer behind a locked door.
        //   recorded   the job placed this Sim (we saw SetupTask place it and know its spot)
        //   freed      a firefighter already freed it once (kFirefighterSaveSims): a later TrappedInRoom is EA's re-trap of a
        //              Sim whose run failed (Panic.InteractionFail), wherever it stands; never moved back
        //   trapped    the situation still has it TrappedInRoom (not convinced, not being carried, still a victim)
        //   alive      the same live Sim object, in the world, not dying
        //   inRoom     it still stands in the room it was trapped in (same lot, level and room)
        public static int Decide(bool on, bool recorded, bool freed, bool trapped, bool alive, bool inRoom)
        {
            if (!recorded || freed || !trapped || !alive || inRoom) return None;
            return on ? PutBack : Would;
        }

        // The forced repro's verdict after one trapped Sim was reset: out of its trap room = the bug (BROKEN); back in it
        // because the hook put it back = FIXED; still in it with no put-back = EA's reset left it there (NOT-REPRODUCED).
        public static string ProbeVerdict(bool inTrapRoom, bool putBack)
        {
            if (!inTrapRoom) return "BROKEN";
            return putBack ? "FIXED" : "NOT-REPRODUCED";
        }

        // The spot SetupTask used: the one placement position gone from the job's list after the call. The index into
        // before of the single key missing from after, or -1 when none or more than one went (not ours to guess). EA
        // removes the very key it placed the Sim on (mPossiblePlacementPositions.Remove).
        public static int TakenSpot<T>(IList<T> before, ICollection<T> after)
        {
            if (before == null || after == null || after.Count != before.Count - 1) return -1;
            int found = -1;
            for (int i = 0; i < before.Count; i++)
            {
                if (after.Contains(before[i])) continue;
                if (found >= 0) return -1;
                found = i;
            }
            return found;
        }
    }
}
