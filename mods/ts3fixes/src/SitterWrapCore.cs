using System;

namespace Ts3Fixes
{
    // Game-independent rule of sitterwrap (SitterWrap.cs, docs/2491). Self-check: tools/selftest/sitterwrap.
    public static class SitterWrapCore
    {
        // Hours until a hired sitter's TimeToLeave while the parents are home (BabysitterSituationBase.ParentsAreStillHome).
        // EA: max(EndTime - Hours24, MinBabysittingTime), meant as "until tonight's end time (23:00), at least the minimum".
        // Hours24 runs 0..23, so after midnight the end time is tomorrow night's: a sitter who arrives at 00:30 stays 23 h,
        // at 03:00 20 h. on: before sunrise (EA's night: SimClock.IsNightTime runs from sunset to sunrise) the night's end
        // time has passed, so she stays EA's minimum. From sunrise on, EA's value.
        // mutant: ["wrap kept","if (on && hours24 < sunrise && sunrise < endTime) return min;",""]
        public static float LeaveHours(int hours24, int endTime, float min, float sunrise, bool on)
        {
            if (on && hours24 < sunrise && sunrise < endTime) return min;
            return Math.Max(endTime - hours24, min);
        }
    }
}
