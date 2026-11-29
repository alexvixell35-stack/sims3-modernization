using System;

namespace Ts3Fixes
{
    // Game-independent decision of LaneWaitSpot.cs (docs/686 §49), checked offline by tools/selftest/lanewaitspot.
    //
    // A lane wait: the game refused a Sim every lane of a portal (stairs, door, gate, ladder) because another Sim holds it
    // from the other end, and queued two route actions: a walk to a waiting spot 0.75-3 m away (a 45-degree cone pointing
    // away from the portal, in the Sim's own room) and then the lane wait itself (ask again every quarter sim-minute for
    // up to 20 sim-minutes). When the waiting-spot plan finds no spot (a small landing, a basement corner), the walk fails
    // and the whole route fails with it: the wait that would have worked is never reached.
    public static class LaneWaitSpotCore
    {
        public const int kKeep = 0, kStay = 1, kWould = 2, kExempt = 3;

        // walkAwayFailed: the waiting-spot walk the game queued has a failed plan.
        public static int Decide(bool walkAwayFailed, bool fixOn, bool inScope)
        {
            if (!walkAwayFailed) return kKeep;   // the game's walk to its waiting spot works: nothing to do
            if (!fixOn) return kWould;
            if (!inScope) return kExempt;
            return kStay;                        // drop the failed walk: the Sim waits for the lane where it stands
        }
    }
}
