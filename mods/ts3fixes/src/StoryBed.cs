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
    // bed, in the bed's own room (RouteToObjectRadialRange). When that room has no such place the plan fails, and EA returns false:
    // no story. The walk only keeps the parent out of the way; the one that matters is EA's later RouteToSlot to the bed.
    // The engine has two results for "no place" (docs/101 par. 4.1): "no destination", or, when a Sim or an object rejected one of the points,
    // "no path" with that object as the blocker and 0 candidates. Seen in game on 1 Jan 2027: a Sim stood outside, 3.9 m from the bed.
    // Fix: for these two results the parent waits where it stands, in EA's own idle loop. readwalk or EA's RouteToSlot then brings it to the bed.
    // A real "no way there", a locked door, an aborted plan and a cancel stay as they were (EA's own call again). A parent within 5 m of the
    // bed keeps EA's path: it may stand on the child's place.
    // The hook is readwalk's (RwRadialHook, ReadWalk.cs). Counters [123180] stories given up (off), [123181] goes on (on), [123182] errors.
    public static partial class Fixes
    {
        const int kStb = 123180;
        static RoutePlanResult sStbPlan;   // for the check: how the last plan of the 3-5 m walk ended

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
                sStbPlan = r.PlanResult;
                return r;
            }
            catch (ResetException) { throw; }
            catch (Exception e)
            {
                if (PatchCounters()[kStb + 2]++ < 3) DiagLine("storybed: error: " + e.GetType().Name + ": " + e.Message);
                return null;
            }
        }

        // No place at all. A search that found no way has candidates (the engine counts them before it searches).
        internal static bool StbNoFloor(Route r)
        {
            RoutePlanResult p = r.PlanResult;
            return p.mType == RoutePlanResultType.FailedBecauseNoDestinationSpecified
                || p.mType == RoutePlanResultType.FailedBecauseNoPathToDestination && p.mBlockerObjectId != 0 && p.mNumCandidatePointsGenerated == 0;
        }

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
