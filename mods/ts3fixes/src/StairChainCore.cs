using System;

namespace Ts3Fixes
{
    // Game-independent rules of stairchain (StairFlow.cs, docs/877). Offline selftest: tools/selftest/stairchain.
    public static class StairChainCore
    {
        public const int kNo = 0, kGo = 1, kWould = 2, kExempt = 3;

        // The walk right after a straight flight is the approach to another straight flight ("chained" flights: the top of
        // one flight next to the bottom of the next, or the other way round). pathIsPortal: the route's next path is a
        // portal approach; nextIsStraightStairs: its portal is a straight staircase; sameStairs: it is the flight just
        // walked (up and straight back down is not a chain); pathLen: that approach's length; maxLen: kStairChainLen.
        public static bool IsChainNext(bool pathIsPortal, bool nextIsStraightStairs, bool sameStairs, float pathLen, float maxLen)
        {
            return pathIsPortal && nextIsStraightStairs && !sameStairs && pathLen >= 0f && pathLen <= maxLen;
        }

        // A straight-stairs approach starts as the walk right after the previous flight: that flight saw this one as its
        // next path (prevChainNext), it has ended (prevDone), and no more than maxGapMin sim-minutes lie between its end
        // and this approach (no other walk, wait or replan in between).
        public static bool IsChainedApproach(bool prevChainNext, bool prevDone, float gapMin, float maxGapMin)
        {
            return prevChainNext && prevDone && gapMin >= 0f && gapMin <= maxGapMin;
        }

        // #957 review: a carried exit record (Sim id -> flight action) is kept only while its Sim object is alive.
        public static bool KeepRecord(bool simAlive) { return simAlive; }

        // Drop the stop animation before the next flight, or the start animation after the first one, between chained
        // flights at any angle (stairflow keeps them over kStairFlowDeg). on: stairchain; inScope: an NPC, or stairchainhh.
        public static int Decide(bool on, bool inScope, bool chained)
        {
            if (!chained) return kNo;
            if (!on) return kWould;
            if (!inScope) return kExempt;
            return kGo;
        }
    }
}
