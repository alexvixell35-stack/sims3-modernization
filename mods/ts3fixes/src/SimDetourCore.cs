namespace Ts3Fixes
{
    // Game-independent rules of simdetour (StandWait.cs hook, SimDetour.cs, docs/977 §3). Offline self-check:
    // tools/selftest/simblockmemo (one runner for both rule files of docs/977).
    //
    // [verified, decompiled ObstacleEncounteredRouteInterruptAction.StandAndWaitCycleHandler] A Sim that stops for a Sim in its
    // way replans the route with "blocked by people" in the wait's first cycle; when that plan succeeds with nothing left in
    // the way the Sim follows it at once, however long it is (out of the room and round through another door, round the
    // house). simdetour keeps the people-free route instead when the detour is long, lets the game's push act, and walks
    // through the Sims still in the way once the shared grace is over (the player's rule: clipping after 2-3 s).
    public static class SimDetourCore
    {
        // A detour worth refusing: at least `extraM` metres and `ratio` times the people-free route. Short side-steps stay.
        public static bool IsLong(float direct, float detour, float ratio, float extraM)
        {
            if (float.IsNaN(direct) || float.IsNaN(detour) || direct <= 0f || detour <= 0f) return false;
            return detour - direct >= extraM && detour >= direct * ratio;
        }

        // The people-free plan we keep must be the route the Sim was on (not a different goal): at most 10% + 0.5 m longer
        // than the remaining distance before the game's replan.
        public static bool SameRoute(float before, float direct)
        {
            if (float.IsNaN(before) || float.IsNaN(direct) || before <= 0f || direct <= 0f) return false;
            return direct <= before * 1.1f + 0.5f;
        }

        // Hold only when the people-free route meets Sims alone: at least one Sim, no object, none standing at the route's
        // end (that Sim is the game's DestinationObstructed case and a new goal may be right).
        public static bool MayHold(int sims, int others, int simsAtEnd) { return sims > 0 && others == 0 && simsAtEnd == 0; }

        public const int kWait = 0, kExitEa = 1, kClear = 2, kDrop = 3, kGrace = 4;

        // One cycle of a held wait (the game's body is not run while the hold lasts, so neither are its replans):
        //   kExitEa  a push request or outside cancel: the game's own exit (pushed = step aside; cancel = route ends);
        //   kClear   nothing in the way any more, or the Sim already ignores obstacles: walk on;
        //   kDrop    an object is in the way now: the hold ends and the game's body runs this very cycle;
        //   kGrace   the Sim stood the grace: walk through the Sims (the game's ignore-obstacles timer);
        //   kWait    push the pushable Sims in the way (the game's own call) and wait one more cycle.
        public static int Held(bool pushOrCancel, bool ignoring, int sims, int others, float stoodMin, float graceMin)
        {
            if (pushOrCancel) return kExitEa;
            if (ignoring) return kClear;
            if (others > 0) return kDrop;
            if (sims == 0) return kClear;
            if (!(stoodMin < graceMin)) return kGrace;  // NaN stood time: the grace is treated as over (no endless hold)
            return kWait;
        }
    }
}
