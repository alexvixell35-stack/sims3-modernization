namespace Ts3Fixes
{
    // Game-independent decisions of the three firefighter-emergency fixes in FireLeads.cs (docs/2001 §6-§8): fireplacesim,
    // firerubblereuse, firejobgoal. Free of game types so the offline self-test (tools/selftest/fireleads) compiles it alone.
    public static class FireLeadsCore
    {
        public const int None = 0, Act = 1, Would = 2, Ea = -1;

        // fireplacesim. FirefighterEmergencySituation.PlaceSimTaskFunction moves the i-th Sim on the lot (bystanders) to the
        // i-th sidewalk spot World.FindPlacesOnRoad returned, and means to fall back to spot 0 plus FindGoodLocationInSameRoom
        // when there are fewer spots than Sims. EA's test is `i > spots`, so i == spots reads one past the end.
        //   EaSpot   EA's index: the spot it reads, or Ea (-1) for its fallback; it reads index i == spots (out of range).
        //   Spot     the intended index: i below spots, else the fallback.
        public static int EaSpot(int i, int spots) { return i > spots ? Ea : i; }
        public static int Spot(int i, int spots) { return i >= 0 && i < spots ? i : Ea; }
        public static bool EaThrows(int i, int spots) { int k = EaSpot(i, spots); return k != Ea && (k < 0 || k >= spots); }

        // Whether one bystander past the spot list is moved to EA's fallback spot. EA itself throws there (nobody moved, the
        // loop and Panic never run); an NPC gets EA's intended fallback; a household / selected Sim only with the hh switch
        // (else it stays where it is, still added as a victim, as EA's loop does for every Sim it reaches).
        public static bool MovePast(bool player, bool hhOn) { return !player || hhOn; }

        // firerubblereuse. Panic.AddSimInteractionOnReset -> AddRubbleTrappedPerson makes a new fireRubblePile for a reset
        // rubble victim although its pile still stands; the old pile stays in RubblePiles (dig progress, a second pile).
        //   livePile  the situation still holds a pile for this Sim that is in the world
        //   on        the runtime switch for this Sim's scope (firerubblereuse, or firerubblereusehh for household Sims)
        public static int Rubble(bool on, bool livePile, bool service)
        {
            if (!livePile || service) return None;
            return on ? Act : Would;
        }

        // firejobgoal. Lot.PlanToLotEx falls back to a LotDestination (any point of the lot) when the lot's entry-point plan
        // fails or the lot has none; that point can sit in a room behind a locked door (FailedBecauseDestinationPortalLocked),
        // and every replan picks another such point. EA's intent is "onto the lot": replan to the outside of the front door,
        // else the lot's entrance point outside, with an ordinary route. Only a plan that failed for the locked destination.
        public static int Goal(bool on, bool portalLocked, bool hasSim)
        {
            if (!portalLocked || !hasSim) return None;
            return on ? Act : Would;
        }

        // Verdicts of the forced repros.
        //   place: Panic set after the place task (EA's throw skips it), fallback placements by the hook
        public static string PlaceVerdict(bool panicSet, int fallbacks)
        {
            if (!panicSet) return "BROKEN";
            return fallbacks > 0 ? "FIXED" : "NOT-REPRODUCED";
        }

        //   rubble: piles held for the reset Sim after the reset, reuses by the hook
        public static string RubbleVerdict(int pilesAfter, int reused)
        {
            if (pilesAfter > 1) return "BROKEN";
            if (pilesAfter < 1) return "NOT-REPRODUCED";
            return reused > 0 ? "FIXED" : "NOT-REPRODUCED";
        }

        //   goal: plans returned FailedBecauseDestinationPortalLocked, replans by the hook
        public static string GoalVerdict(int lockedResults, int replanned)
        {
            if (lockedResults > 0) return "BROKEN";
            return replanned > 0 ? "FIXED" : "NOT-REPRODUCED";
        }
    }
}
