namespace Ts3Fixes
{
    // cribwait's rule (CribWait.cs, docs/703), no game types so the self-test (tools/selftest/cribwait) runs it offline.
    public static class CribWaitCore
    {
        public const int kKeep = 0, kWould = 2, kExempt = 3, kEnd = 4;  // 1 (kTry) retired with the replan without the held child (docs/703 §8)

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
    }
}
