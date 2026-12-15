namespace Ts3Fixes
{
    // Pure verdicts of the FS-10 correctness check (FarSimCorrect.cs, test audit docs/393 part B, gap 9): who a forced go-far may
    // take (never a household, selected or unknown-scope Sim), the must-be-0 counters and each line's pass rule. No game types.
    public static class FarSimCorrectCore
    {
        // forced go-far candidate: a live human NPC in the world, not a player Sim (IsPlayerSim: household, selected, unknown
        // scope), not in a rabbit hole, not parked already
        public static bool Candidate(bool alive, bool human, bool inWorld, bool player, bool inRabbitHole, bool parked)
        {
            return alive && human && inWorld && !player && !inRabbitHole && !parked;
        }

        // the refusal's tally key: the text before " (", except T1 and no-record refusals, which keep their state
        public static string RefusedKey(string no)
        {
            int cut = no.IndexOf(" (");
            return cut > 0 && !no.StartsWith("T1") && !no.StartsWith("no live") ? no.Substring(0, cut) : no;
        }

        // must-be-0 counters: half built, [5177], [5207], [5218], [5219], the machine's household counters
        public static bool Whole(int halfBuilt, int c5177, int c5207, int c5218, int c5219, long household)
        {
            return halfBuilt == 0 && c5177 == 0 && c5207 == 0 && c5218 == 0 && c5219 == 0 && household == 0;
        }

        // "household expect fixed": every household Sim refused and none parked or owned
        public static bool HouseholdOk(int all, int refused, bool whole) { return all > 0 && refused == all && whole; }
        public static bool HouseholdRefused(bool forceRefused, bool parked, bool owned) { return forceRefused && !parked && !owned; }

        // "reload expect fixed": nothing parked, owned, far or half built after the load
        public static bool ReloadOk(int parked, int owned, bool far, int halfBuilt) { return parked == 0 && owned == 0 && !far && halfBuilt == 0; }
        public static bool FarRecord(int state) { return state >= FarSimModel.GoFarPending && state <= FarSimModel.PendingLive; }

        // line rules
        public static bool TimerOk(long fire, bool parkedAtFire, long due, long lateTicks, int count, int baseCount)
        {
            return fire >= 0 && !parkedAtFire && fire - due <= lateTicks && count > baseCount;
        }
        public static bool StoryOk(int wakes, int baseCount, int ownerConflict, int errors) { return wakes > baseCount && ownerConflict == 0 && errors == 0; }
        public static bool TravelOk(int count, int baseCount, int parkedAfterFlush) { return count > baseCount && parkedAfterFlush == 0; }
        public static bool SaveOk(int flushes, int parkedAtSave, bool whole) { return flushes > 0 && parkedAtSave == 0 && whole; }
        public static bool Verdict(bool ok, bool left, bool whole) { return ok && left && whole; }
    }
}
