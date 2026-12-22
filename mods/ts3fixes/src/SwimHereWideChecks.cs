using Sims3.SimIFace;

namespace Ts3Fixes
{
    // swimherewide harness check (docs/2692). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SwimHereWideCheck run: the rule rows (goal-side failures retried, no-path not; same pool only) and the counters.
        //   result  one line "swimherewide result (switch on|off): would 29171=, fixed 29170=, no spot 29172=, errors 29173="
        //           (also to ts3native.log for the queue's logRequire)
        public static object SwimHereWideCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("swimherewide");
            if (what == "result")
            {
                string line = "swimherewide result (switch " + (on ? "on" : "off") + "): would 29171=" + c[kSwhWould] + ", fixed 29170=" + c[kSwhFixed]
                    + ", no spot 29172=" + c[kSwhNone] + ", errors 29173=" + c[kSwhErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "swimherewide <run|result>";
            bool rows = SwhGoalSide(RoutePlanResultType.FailedBecauseDestinationPointsAreAllObstructed) && SwhGoalSide(RoutePlanResultType.FailedDestinationBlockedBySim)
                && SwhGoalSide(RoutePlanResultType.FailedBecauseNoDestinationSpecified) && !SwhGoalSide(RoutePlanResultType.FailedBecauseNoPathToDestination)
                && !SwhGoalSide(RoutePlanResultType.Succeeded) && SwhSamePool(5, 5) && !SwhSamePool(5, 6) && !SwhSamePool(0, 0)
                && kSwhMinRadius == 1f && kSwhRadius > kSwhMinRadius;
            return "swimherewide check (switch " + (on ? "on" : "off") + ", ring " + kSwhMinRadius + "-" + kSwhRadius + " m): rows=" + rows
                + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; would 29171=" + c[kSwhWould] + ", fixed 29170=" + c[kSwhFixed]
                + ", no spot 29172=" + c[kSwhNone] + ", errors 29173=" + c[kSwhErrors];
        }
    }
}
