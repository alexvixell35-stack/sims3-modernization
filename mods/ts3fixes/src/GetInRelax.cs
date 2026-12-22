using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // getinrelax / getinrelaxhh (tuning kGetInRelax / kGetInRelaxHh, both ON by default: the user's 2026-12-22 decision
    // for car / taxi logic improvements, smooth clipping allowed; docs/2743). Logic improvement, car boarding.
    //
    // [verified, decompiled Vehicle.RouteToAndGetIn, PrePutIn, CreateGetInRoute] A Sim that is outdoors and within
    // kPrePutInDistance (10 m) of the car is not routed at all: RouteToAndGetIn fades it out and seats it. Any other Sim
    // gets ONE route to a ring of 2 m .. kVehicleGetInRadius (3.5 m) around the car centre; when that route does not plan
    // or ends short, PrePutIn returns false, RouteToAndGetIn returns false and nothing tries again. A car against a fence,
    // a hydrant, another parked car or a narrow road leaves no free point in that thin ring: the group follower is dropped
    // (GoHereWithSituation), the carpool / school bus / pickup rider misses the ride, a service driver's
    // DriveAwayInNpcCar fails.
    // Rule: only after EA's own PrePutIn said no (car, not boat; the Sim still has a posture and none of the route's
    // interrupt exit reasons), one more route is made the way CreateGetInRoute makes it, with the ring's outer radius
    // set to EA's own no-route boarding distance (Vehicle.kPrePutInDistance, read at use). It is walked only when it
    // plans and its end point is outdoors. When the Sim then stands outdoors within that distance, PrePutIn answers yes
    // and EA's RouteToAndGetIn boards by its usual fade: exactly the state from which EA boards a Sim without any route.
    // No new distance, no tuning change, no teleport: the Sim walks a real route (locked doors stay locked), and the
    // fade is EA's own boarding. A direct player order is helped, never redirected. Boats keep their own path.
    // Household Sims: getinrelaxhh; everyone else: getinrelax.
    //
    // Counters: [29930] boarded after the wider route, NPC; [29931] same, household; [29932] would, NPC (switch off; the
    // wider route planned to an outdoor spot, not walked); [29933] would, household; [29934] errors; [29935] EA ring
    // failures the rule looked at; [29936] wider route did not plan; [29937] wider spot indoors, not walked; [29938]
    // wider walk ended short or indoors. Check: GetInRelaxChecks.cs.
    public static partial class Fixes
    {
        const int kGirFixed = 29930, kGirFixedHh = 29931, kGirWould = 29932, kGirWouldHh = 29933, kGirErrors = 29934, kGirSeen = 29935,
            kGirNoPlan = 29936, kGirIndoor = 29937, kGirShort = 29938;
        const int kGirInterrupt = 35376;  // the exit reasons EA's CreateGetInRoute puts on its route
        const float kGirMinRadius = 2f, kGirSpacing = 0.15f;  // EA's CreateGetInRoute values (literals there, not tuning)

        static void ApplyGetInRelax()
        {
            Patch(typeof(Vehicle), "PrePutIn", new Type[] { typeof(Sim) }, typeof(GirPreHook), "PreHook", "PreOrig");
        }

        // Pure (also used by the check): the rule looks at this failed PrePutIn.
        internal static bool GirEligible(bool eaOk, bool isBoat, bool hasPosture, bool interrupted, float preDist)
        {
            return !eaOk && !isBoat && hasPosture && !interrupted && preDist > kGirMinRadius;
        }

        // Pure: EA's own no-route boarding state (outdoors, within kPrePutInDistance of the car).
        internal static bool GirCanBoard(bool inside, float distSq, float preDist) { return !inside && distSq <= preDist * preDist; }

        static bool GirInside(Vector3 p) { return GlobalFunctions.IsInside(p.x, p.y, p.z, 0f); }

        // After EA's PrePutIn answered no. True = the Sim now stands where EA boards without a route.
        internal static bool GirRetry(Vehicle veh, Sim a)
        {
            int[] c = PatchCounters();
            try
            {
                if (veh == null || a == null || veh.HasBeenDestroyed || a.HasBeenDestroyed) return false;
                float pre = Vehicle.kPrePutInDistance;
                if (!GirEligible(false, veh is Boat, a.Posture != null, a.HasExitReason((ExitReason)kGirInterrupt), pre)) return false;
                c[kGirSeen]++;
                bool hh = IsPlayerSim(a);
                Route r = a.CreateRoute();
                r.SetOption(Route.RouteOption.EnablePlanningAsCar, false);
                RadialRangeDestination d = new RadialRangeDestination();
                d.mCenterPoint = veh.Position;
                d.mfMinRadius = kGirMinRadius;
                d.mfMaxRadius = pre;
                d.mfPreferredSpacing = kGirSpacing;
                d.ScoreFunctionWeights[0] = 1f;
                r.AddDestination(d);
                r.Plan();
                r.ExitReasonsInterrupt = kGirInterrupt;
                Vector3 dest;
                if (!r.PlanResult.Succeeded() || !r.GetDestPoint(out dest)) { c[kGirNoPlan]++; return false; }
                if (GirInside(dest)) { c[kGirIndoor]++; return false; }
                if (!ShortcutOn(hh ? "getinrelaxhh" : "getinrelax")) { c[hh ? kGirWouldHh : kGirWould]++; return false; }
                bool ok = a.DoRoute(r);
                if (veh.HasBeenDestroyed || a.HasBeenDestroyed) return false;
                if (!ok || !GirCanBoard(GirInside(a.Position), (veh.Position - a.Position).LengthSqr(), pre)) { c[kGirShort]++; return false; }
                c[hh ? kGirFixedHh : kGirFixed]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kGirErrors]++; return false; }
        }

        public class GirPreHook
        {
            public bool PreHook(Sim a)
            {
                if (PreOrig(a)) return true;
                return GirRetry((Vehicle)(object)this, a);
            }
            public bool PreOrig(Sim a) { return false; } // receives Vehicle.PrePutIn's original header
        }
    }
}
