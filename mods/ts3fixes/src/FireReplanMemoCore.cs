namespace Ts3Fixes
{
    // Game-independent rule of firereplanmemo / firereplanmemohh (FireReplanMemo.cs, docs/995). Self-check:
    // tools/selftest/repickmemo (same runner as RepickMemoCore).
    //
    // A ReactToFire plan of one Sim to one fire ended with a locked destination door. The next plan of that Sim (a new
    // ReactToFire Run or the RoomChanged replan) may reuse that failed result instead of planning again only when nothing
    // a plan reads has changed: same FireSource, same nearest fire, the Sim in the same lot and room, and the door / fire
    // generation unchanged (DoorGen's hooks: door locks, owners, privacy handlers, fire on the lot, household and role
    // changes, IgnoreDoorLocks). A real plan still runs at least every kMaxSkips reuses and kMaxAgeTicks after the planned
    // failure (inputs no hook sees). The lock is never bypassed: the reused result is EA's own failed plan, so the Sim's
    // route fails and the reaction goes on exactly as it does after a planned failure.
    public sealed class FireReplanMemoCore
    {
        public const int kPortalLocked = 18;  // RoutePlanResultType.FailedBecauseDestinationPortalLocked
        public const int kMaxSkips = 8;

        public const int kPlan = 0, kReuse = 1;

        public sealed class Row
        {
            public ulong Source, Fire, Lot;
            public int Room, Result, Skips;
            public long Gen, At;
        }

        // row: the Sim's last planned failure (null: none). now / gen: the current tick and door-fire generation.
        public static int Decide(Row row, bool on, ulong source, ulong fire, ulong lot, int room, long gen, long now, long maxAgeTicks)
        {
            if (!on || row == null || fire == 0) return kPlan;
            if (row.Result != kPortalLocked) return kPlan;
            if (row.Source != source || row.Fire != fire || row.Lot != lot || row.Room != room || row.Gen != gen) return kPlan;
            if (now < row.At || now - row.At >= maxAgeTicks) return kPlan;  // clock went back, or too old
            if (row.Skips >= kMaxSkips) return kPlan;
            return kReuse;
        }

        // after a real plan: a locked failure starts a fresh row, anything else drops it (null)
        public static Row AfterPlan(int result, ulong source, ulong fire, ulong lot, int room, long gen, long now)
        {
            if (result != kPortalLocked || fire == 0) return null;
            Row r = new Row();
            r.Source = source; r.Fire = fire; r.Lot = lot; r.Room = room; r.Result = result; r.Gen = gen; r.At = now;
            return r;
        }
    }
}
