namespace Ts3Fixes
{
    // Game-independent rule of CarpoolGoing1215.cs (docs/2072). Self-check: tools/selftest/cgwfix1215.
    public static class CarpoolGoing1215Core
    {
        // EA's three tests of Occupation.IsSimGoingToWork, in EA's order, applied to the queue head instead of the running interaction:
        // counts as working, targets the job lot, else ITakeSimToWorkLocation.IsTakingSimToWork() (false when not that interface).
        public static bool HeadCounts(bool countsAsWorking, bool targetsJobLot, bool takesSimToWork, bool isTakingSimToWork)
        {
            if (countsAsWorking) return true;
            if (targetsJobLot) return true;
            return takesSimToWork && isTakingSimToWork;
        }
    }
}
