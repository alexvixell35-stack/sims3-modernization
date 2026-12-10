namespace Ts3Fixes
{
    // cribwait's rule (CribWait.cs, docs/703), no game types so the self-test (tools/selftest/cribwait) runs it offline.
    public static class CribWaitCore
    {
        public const int kKeep = 0, kTry = 1, kWould = 2, kExempt = 3, kEnd = 4;

        // Crib emptied during the walk (two Sims racing for one crib child): a blocked cycle of a Sim whose Crib.Hold walks to
        // a crib that no longer holds a child. EA's Hold.Run, once at the slot, exits when the crib's Child is null; the walk
        // there only waits on the Sim who took the child. isHold: the waiter's running or head interaction is Crib.Hold on
        // the route's destination crib; cribHasChild: Crib.Child != null. kEnd = the wait ends now with EA's outcome.
        public static int EmptyCrib(bool isHold, bool cribHasChild, bool fixOn, bool inScope)
        {
            if (!isHold || cribHasChild) return kKeep;
            if (!fixOn) return kWould;
            return inScope ? kEnd : kExempt;
        }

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
