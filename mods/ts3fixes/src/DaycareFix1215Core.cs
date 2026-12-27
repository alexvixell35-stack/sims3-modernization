namespace Ts3Fixes
{
    // Game-independent rules of DaycareFix1215.cs (docs/2065). Self-check: tools/selftest/dcrfix1215.
    public static class DaycareFix1215Core
    {
        // problemchildclear: DaycareChildManagerProblemChild.Cleanup calls the static ClearProblemChild, which zeroes the town-wide
        // ProblemChildSimDescId whichever child is leaving. Returns the id that must stand after Cleanup: the id read before it when that
        // belonged to another child (this manager's child is not the problem child any more), else what EA left.
        public static ulong IdAfterCleanup(bool on, ulong before, ulong after, ulong thisChild)
        {
            if (on && before != 0 && before != thisChild && after == 0) return before;
            return after;
        }
    }
}
