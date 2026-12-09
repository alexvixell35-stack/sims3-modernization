namespace Ts3Fixes
{
    // cribwait's rule (CribWait.cs, docs/703), no game types so the self-test (tools/selftest/cribwait) runs it offline.
    public static class CribWaitCore
    {
        public const int kKeep = 0, kTry = 1, kWould = 2, kExempt = 3;

        // A blocked stand-and-wait cycle whose people-aware replan failed. noDest: FailedBecauseNoDestinationSpecified;
        // noPath: FailedBecauseNoPathToDestination; blockerIsHeld: the plan's blocker is one of the held children.
        // held: babies / toddlers that sit in the route's destination object (crib, high chair) and cannot route.
        // tried: this wait already planned with them ignored. fixOn: cribwait; inScope: NPC, or cribwaithh for household Sims.
        public static int Decide(bool noDest, bool noPath, bool blockerIsHeld, int held, bool tried, bool fixOn, bool inScope)
        {
            if (held <= 0 || tried) return kKeep;
            if (!noDest && !(noPath && blockerIsHeld)) return kKeep;
            if (!fixOn) return kWould;
            return inScope ? kTry : kExempt;
        }

        // Is the Sim one of the destination's held children? Its posture sits in the destination object and does not route.
        public static bool Held(bool containerIsDest, bool postureRoutes, bool toddlerOrBelow, bool isWaiter)
        {
            return containerIsDest && !postureRoutes && toddlerOrBelow && !isWaiter;
        }
    }
}
