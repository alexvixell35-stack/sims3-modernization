namespace Ts3Fixes
{
    // docs/391 §5 a1 (MP-1 cloudedarrive): pure rules of the arrival guard in Sim.InternalOnSetLotCurrent (CloudedArrive.cs).
    // No game types: the selftest (tools/selftest/cloudedarrive) compiles this file alone.
    public static class CloudedArriveCore
    {
        public const int kLoaded = 0, kClouded = 1, kLoading = 2, kUnloading = 3;
        public const int kNone = 0, kPageIn = 1, kFarNext = 2, kActivate = 3;

        // the teleport gate's order (TpGateCore.State): a drop in progress first, then a sliced load, then out
        public static int State(bool unloading, bool loading, bool clouded)
        {
            if (unloading) return kUnloading;
            if (loading) return kLoading;
            return clouded ? kClouded : kLoaded;
        }

        // household / selected / unknown scope (household = true): the lot pages in (Loading: activated whole) so the vanilla objects
        // are back before control returns to the mover. Unseen NPC with far-Sim's unload take on: far takes it on the next tick (never
        // inside its own lot-update dispatch, docs/391 §5); a decline pages in. Every other NPC: page in, as vanilla. Never a de-sim.
        public static int Decide(int state, bool household, bool unseen, bool farOn)
        {
            if (state == kLoaded) return kNone;
            if (!household && unseen && farOn) return kFarNext;
            return state == kLoading ? kActivate : kPageIn;
        }

        public static string StateName(int s) { return s == kClouded ? "clouded" : s == kLoading ? "loading" : s == kUnloading ? "unloading" : "loaded"; }
        public static string ActionName(int a) { return a == kPageIn ? "pagein" : a == kFarNext ? "far-next-tick" : a == kActivate ? "activate" : "none"; }

        // one line per decision: clouded-arrive: <state> why= sim= lot= scope= action= ms=
        public static string Line(int state, string why, string sim, ulong lot, bool household, int action, double ms)
        {
            // one format string: the queue dry-run reads it whole (a + chain with runtime words cannot be checked)
            return string.Format("clouded-arrive: {0} why={1} sim={2} lot=0x{3:X16} scope={4} action={5} ms={6:0.0}",
                StateName(state), why, sim, lot, household ? "household" : "npc", ActionName(action), ms);
        }

        // deferred work keeps trying for this many ticks (a flushed drop settles first, docs/370 §114), then the live scan owns the lot
        public const int kRetryTicks = 300;
        public static bool Retry(int ticks, bool stillOut) { return stillOut && ticks < kRetryTicks; }
    }
}
