using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // servingwaitring / servingwaitringhh (docs/686 §54): Sims waiting their turn at a platter or cake stand on its take spot.
    // [verified, decompiled EA and simler90 UPDATE242 alike] ServingContainerGroup.RunBodyForGrabAServing walks each Sim to
    // PlanToPointRadialRange(Target.Position, CarryRouteToObjectRadius, 2 m, full circle, PreferNearestToRouteOrigin) and
    // then waits in the platter's SimLine. The Sim whose turn comes walks to the take spot: the routing spot of the
    // platter's surface slot (SurfaceSlot.RouteToSurfaceSlot), or a point CarryRouteToObjectRadius from a platter on the
    // floor (RouteToObjectRadius). The waiting ring starts at that same radius, so waiting Sims stand on or next to the
    // take spot. [measured] pdc-1212i EA arm (8 Sims, a platter on a counter, BowlLarge radius 1 m): the waiters stood
    // 1.0-1.8 m from the platter, three 0.5-0.8 m from the take spot; the Sims whose turn came failed 3 walks with
    // FailedBecauseNoDestinationSpecified, and 2 Sims timed out after 21 sim-min.
    // Fix: when a Grab a Serving is about to wait (the line has somebody in it) and the Sim stands closer than the radius
    // plus kSwrGap, it first walks to a ring kSwrGap to kSwrGap + kSwrDepth beyond the radius (the game's own plan, the
    // nearest point, facing the platter). A failed plan leaves the Sim where it stands (the game's behaviour).
    // Household and selected Sims need servingwaitringhh. Hook: ShareLanes.cs WaitHook (SimQueue.WaitForTurn), after the
    // line skips of servingshare, so a Sim that does not wait is not moved.
    public static partial class Fixes
    {
        // [9442-9445] servingwaitring: walked back / plan failed (stayed) / already clear / errors
        const int kSwrBack = 9442, kSwrPlanFail = 9443, kSwrClear = 9444, kSwrErrors = 9445;
        const float kSwrGap = 0.7f, kSwrDepth = 1.5f;

        static void SwrStepBack(InteractionInstance interaction, SimQueue line)
        {
            if (!(interaction is ServingContainerGroup.ServingContainerGroup_GrabAServing)) return;
            try
            {
                ServingContainerGroup t = interaction.Target as ServingContainerGroup;
                Sim a = interaction.InstanceActor;
                if (t == null || a == null || !object.ReferenceEquals(line, t.SimLine) || line.MemberCount() == 0) return;
                if (!ShortcutOn("servingwaitring") || (IsPlayerSim(a) && !ShortcutOn("servingwaitringhh"))) return;
                int[] c = PatchCounters();
                float min = t.CarryRouteToObjectRadius + kSwrGap;
                Vector3 d = a.Position - t.Position;
                d.y = 0f;
                if (d.Length() >= min) { c[kSwrClear]++; return; }
                Route r = a.CreateRoute();
                r.SetOption(Route.RouteOption.DoLineOfSightCheckUserOverride, true);
                if (!r.PlanToPointRadialRange(t.Position, min, min + kSwrDepth, Vector3.UnitZ, 360f,
                        RouteDistancePreference.PreferNearestToRouteOrigin, RouteOrientationPreference.TowardsObject).Succeeded())
                {
                    c[kSwrPlanFail]++;
                    return;
                }
                c[kSwrBack]++;
                a.DoRoute(r);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSwrErrors]++; }
        }

        public static string ServingWaitRingCheck()
        {
            int[] c = PatchCounters();
            return "servingwaitring " + (ShortcutOn("servingwaitring") ? "on" : "off") + (ShortcutOn("servingwaitringhh") ? " +hh" : "")
                + ": walked back " + c[kSwrBack] + ", plan failed (stayed) " + c[kSwrPlanFail] + ", already clear " + c[kSwrClear]
                + ", errors " + c[kSwrErrors];
        }
    }
}
