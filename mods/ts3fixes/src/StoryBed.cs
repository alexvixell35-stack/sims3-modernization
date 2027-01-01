using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // storybed (docs/12706), ON by default. A parent gives up a bedtime story when the child's room is small.
    //
    // Bed.Bed_ReadToSleep.Run: while the child is on the way into the bed, a parent more than 5 m from it walks to a place 3 to 5 m from the
    // bed, in the bed's own room (RouteToObjectRadialRange). When that room has no such place the plan ends in "no destination", and EA
    // returns false: no story. The walk only keeps the parent out of the way; the one that matters is EA's later RouteToSlot to the bed.
    // Fix: for that one result the parent waits where it stands, in EA's own idle loop. readwalk or EA's RouteToSlot then brings it to the bed.
    // A real "no way there", a locked door, an aborted plan and a cancel stay as they were (EA's own call again). A parent within 5 m of the
    // bed keeps EA's path: it may stand on the child's place.
    // The hook is readwalk's (RwRadialHook, ReadWalk.cs). Counters [123180] stories given up (off), [123181] goes on (on), [123182] errors.
    public static partial class Fixes
    {
        const int kStb = 123180;
        static string sStbPlan = "";   // for the check: how the last plan of the 3-5 m walk ended

        static void ApplyStoryBed()
        {
            if (sRwMissing.Length > 0) AppliedLog().Add("storybed: not installed, readwalk's hook misses: " + sRwMissing);
        }

        internal static bool StbFar(Sim me, Bed bed) { return (me.Position - bed.Position).LengthSqr() > 25f; }

        // EA's plan of RoutingComponent.RouteToObjectRadialRange, without the walk. null = our error, EA's call follows.
        static Route StbPlan(Sim me, Bed bed, float min, float max)
        {
            try
            {
                Route r = me.CreateRoute();
                r.SetOption(Route.RouteOption.DoLineOfSightCheckUserOverride, true);
                r.SetOption(Route.RouteOption.OffsetDestinationForLongAnimals, false);
                r.PlanToPointRadialRange(bed, bed.Position, min, max, RouteDistancePreference.PreferNearestToRouteDestination, RouteOrientationPreference.TowardsObject,
                    bed.LotCurrent == null ? 0uL : bed.LotCurrent.LotId, new int[] { bed.RoomId });
                sStbPlan = r.PlanResult.mType.ToString();
                return r;
            }
            catch (ResetException) { throw; }
            catch (Exception e)
            {
                if (PatchCounters()[kStb + 2]++ < 3) DiagLine("storybed: error: " + e.GetType().Name + ": " + e.Message);
                return null;
            }
        }

        internal static bool StbNoFloor(Route r) { return r.PlanResult.mType == RoutePlanResultType.FailedBecauseNoDestinationSpecified; }

        // true = the story goes on without the walk
        static bool StbWaits()
        {
            bool on = ShortcutOn("storybed");
            PatchCounters()[on ? kStb + 1 : kStb]++;
            return on;
        }

        // The rest of EA's method with the plan that is there already: the walk, or its failure. No catch: a reset must unwind the Sim's stack.
        static bool StbWalk(Sim me, Bed bed, Route r)
        {
            Vector3 was = bed.Position;
            if (!me.DoRoute(r)) return false;
            if (was == bed.Position) return true;
            me.PlayRouteFailure(bed.GetThoughtBalloonThumbnailKey());
            return false;
        }
    }
}
