using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Horses get goals they can reach (docs/12779). Three switches, all ON by default (EA bugs, Pets). No tuning change, nothing new in a save.
    // [verified, decompiled] each; simler90's core has EA's bodies in all four methods.
    //
    //   ridetothedoor  VisitCommunityLot (an open venue) and GoHome plan the way of a rider nobody plays to a place inside the building. The horse gets the same
    //                  point, and only its room counts (GoHereWithHoldingInteraction), so its three tries end at the door. RemoveFollower then takes the rider
    //                  out with the horse, and the trip is over. VisitLot sends riders to the mailbox instead. Here the two orders do the same: the mailbox, or
    //                  EA's entry points of the lot. EA lets only followers get off at the end of a trip, not a
    //                  rider who leads it, so she gets EA's order for them: tie the horse to a free hitching post of the lot, else Dismount. She goes in on
    //                  foot when she wants something inside.
    //   horsenapspot   HorseNap takes the favourite spot, or the place of a sleeping friend, mate or mother, without asking for a way. No way: no nap.
    //                  Without such a place EA lets the horse nap where it stands. That is what it does now when no way leads to the place.
    //   horsesniff     HorseInvestigate draws one thing within 20 m and gives up when no way leads to a free place beside it, as at a pickup that is hemmed in.
    //                  A thing without a way is now drawn again, four draws at most. A car with room beside it may still be drawn.
    //
    // Counters: 125690 trips to a place inside left to EA (off) / 125691 outdoor goals given (on) / 125692 errors / 125693 no way outside either (on).
    //           125700 naps at a place without a way (off) / 125701 naps on the spot instead (on) / 125702 errors.
    //           125710 ideas that failed at a thing without a way (off) / 125711 ideas where something was left out (on) / 125712 errors.
    public static partial class Fixes
    {
        const int kHsgRide = 125690, kHsgNap = 125700, kHsgSniff = 125710;

        delegate GameObject HsgFind(Vector3 at, GameObject.GetObjectForCommonInteractionAdditionalTest test);

        static readonly FieldInfo sHsgThing = typeof(Sim.HorseInvestigate).GetField("mObject", kInstAll);
        static readonly MethodInfo sHsgFindM = typeof(GameObject).GetMethod("GetObjectForCommonInteraction", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null,
            new Type[] { typeof(Vector3), typeof(GameObject.GetObjectForCommonInteractionAdditionalTest) }, null);

        static readonly List<Sim> sHsgSent = new List<Sim>();  // riders on a trip with our goal, gone at its end or when the next one begins

        static void ApplyHorseGoals()
        {
            // followveh (main) swaps the same method later and goes on top: it hands on the order's list.
            Patch(typeof(SimRoutingComponent), "DoRouteWithFollowers",
                new Type[] { typeof(Route), typeof(List<Sim>), typeof(GoHereWithSituation.OnFailBehavior), typeof(Vector3) },
                typeof(HsgRideHook), "TripHook", "TripOrig");
            Patch(typeof(Sim), "CreateJigAndRoute",
                new Type[] { typeof(Sim), typeof(SocialJigOnePerson).MakeByRefType(), typeof(string), typeof(ProductVersion), typeof(Vector3) },
                typeof(HsgNapHook), "JigHook", "JigOrig");
            if (sHsgThing == null || sHsgFindM == null) AppliedLog().Add("horsesniff: not found: HorseInvestigate.mObject or GameObject.GetObjectForCommonInteraction");
            else Patch(typeof(Sim.HorseInvestigate), "Run", Type.EmptyTypes, typeof(HsgSniffHook), "RunHook", "RunOrig");
        }

        static void HsgError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // Is there a way for the animal to within 'far' metres of the place, in the room of the place?
        static bool HsgWay(Sim horse, Vector3 to, float far)
        {
            LotLocation at = default(LotLocation);
            ulong lot = World.GetLotLocation(to, ref at);
            Route r = horse.CreateRoute();
            r.SetOption(Route.RouteOption.EnablePlanningAsCar, false);
            r.PlanToPointRadialRange(to, 0f, far, RouteDistancePreference.PreferNearestToRouteDestination, RouteOrientationPreference.NoPreference, lot, new int[] { at.mRoom });
            return r.PlanResult.Succeeded();
        }

        // ---- ridetothedoor -----------------------------------------------------------------------------------------------

        // The goal of a planned way lies in a room of this lot.
        static bool HsgInside(Route r, Lot lot, out Vector3 goal)
        {
            LotLocation at = default(LotLocation);
            return r.GetDestPoint(out goal) && World.GetLotLocation(goal, ref at) == lot.LotId && at.mRoom != 0;
        }

        static Sim HsgOwnHorse(Sim rider, List<Sim> followers)
        {
            for (int i = 0; i < followers.Count; i++)
            {
                Sim s = followers[i];
                if (s != null && !s.HasBeenDestroyed && s.IsHorse && s.Household != null && s.Household == rider.Household) return s;
            }
            return null;
        }

        // EA's outdoor goal of VisitLot, else its second one. Null: no way leads to either.
        static Route HsgOutdoors(Sim rider, Lot lot, Route.RouteMetaType kind)
        {
            Vector3 goal;
            Route r = null;
            if (lot.RouteToMailbox(rider, Lot.kMailboxHorseRouteMin, Lot.kMailboxHorseRouteMax, ref r, false) && !HsgInside(r, lot, out goal)) return r;
            r = rider.CreateRoute();
            r.SetRouteMetaType(kind);
            lot.PlanToLotEx(r);
            return r.PlanResult.Succeeded() && !HsgInside(r, lot, out goal) ? r : null;
        }

        // The way the trip is to take: EA's own, or one that ends outside.
        static Route HsgTripWay(Sim rider, Route r, List<Sim> followers)
        {
            try
            {
                sHsgSent.Remove(rider);  // a trip that was reset never came to its end
                if (followers == null || followers.Count == 0 || r == null || rider == null || !rider.IsHuman || IsPlayerSim(rider)) return r;
                InteractionInstance order = rider.CurrentInteraction;
                if (!(order is VisitCommunityLot) && !(order is GoHome)) return r;
                Lot lot = order.Target as Lot;
                Sim horse = HsgOwnHorse(rider, followers);
                Vector3 goal;
                if (lot == null || horse == null || !r.PlanResult.Succeeded() || !HsgInside(r, lot, out goal)) return r;
                if (HsgWay(horse, goal, GoHereWithSituation.MaxFollowerRadius)) return r;  // an open arch or a barn: the horse may go in
                if (rider == sHsgRider) sHsgInside++;  // the harness check's rider; null in play
                if (!ShortcutOn("ridetothedoor")) { PatchCounters()[kHsgRide]++; return r; }
                Route door = HsgOutdoors(rider, lot, r.GetRouteMetaType());
                if (door == null) { PatchCounters()[kHsgRide + 3]++; return r; }
                door.DoRouteFail = r.DoRouteFail;  // outwithouthorse reads EA's last try from it
                door.ExitReasonsInterrupt = r.ExitReasonsInterrupt;
                if (sHsgSent.Count > 64) sHsgSent.Clear();
                sHsgSent.Add(rider);
                PatchCounters()[kHsgRide + 1]++;
                return door;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { HsgError("ridetothedoor", kHsgRide, e); return r; }
        }

        // Can the horse get to a free side of the post? The same plan as in EA's tie-up order, which leaves the rider on the horse when it fails.
        static bool HsgPostWay(Sim horse, IHitchingPost p)
        {
            Route r = horse.CreateRoute();
            r.SetOption(Route.RouteOption.OffsetDestinationForLongAnimals, false);
            return r.PlanToSlot(p, p.PartComponent.GetRoutingSlotsNotBeingUsed()).Succeeded();
        }

        // The nearest free hitching post on the lot that the horse can get to (EA's choice in GoHereWithHoldingInteraction, which asks for no way), or null.
        static IHitchingPost HsgPost(Sim horse, Lot lot)
        {
            IHitchingPost best = null;
            float least = float.MaxValue;
            foreach (IHitchingPost p in lot.GetObjects<IHitchingPost>())
            {
                float far = (p.Position - horse.Position).LengthSqr();
                if (far >= least || !p.PartComponent.HasEmptyParts() || !HsgPostWay(horse, p)) continue;
                best = p;
                least = far;
            }
            return best;
        }

        // After such a ride: off the horse, before anything else the order brings.
        static bool HsgTripEnd(Sim rider, bool good)
        {
            try
            {
                HsgTripSeen(rider, good);
                if (rider == null || !sHsgSent.Remove(rider) || !good || rider.HasBeenDestroyed || IsPlayerSim(rider) || !rider.IsInRidingPosture) return good;
                InteractionInstance order = rider.CurrentInteraction;
                Sim horse = rider.Posture.Container as Sim;
                Lot lot = order == null ? null : order.Target as Lot;
                if (lot == null || order.Cancelled || horse == null) return good;
                IHitchingPost post = HsgPost(horse, lot);
                if (rider == sHsgRider) sHsgTieUp = post != null;  // the harness check's rider
                InteractionDefinition off = post == null ? Sim.Dismount.Singleton : post.GetTieUpMountedDefinition();
                rider.InteractionQueue.PushAsContinuation(off.CreateInstance(post == null ? (IGameObject)horse : post, rider, rider.ForcePushPriority(), order.Autonomous, order.CancellableByPlayer), true);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { HsgError("ridetothedoor", kHsgRide, e); }
            return good;
        }

        public class HsgRideHook : SimRoutingComponent
        {
            public bool TripHook(Route r, List<Sim> followers, GoHereWithSituation.OnFailBehavior failBehavior, Vector3 teleportLocation)
            {
                return HsgTripEnd(OwnerSim, TripOrig(HsgTripWay(OwnerSim, r, followers), followers, failBehavior, teleportLocation));
            }
            public bool TripOrig(Route r, List<Sim> followers, GoHereWithSituation.OnFailBehavior failBehavior, Vector3 teleportLocation) { return false; } // receives SimRoutingComponent.DoRouteWithFollowers' body
        }

        // ---- horsenapspot ------------------------------------------------------------------------------------------------

        // The place EA offers, or none when no way leads there. EA then takes the ground the horse stands on.
        static Vector3 HsgNapSpot(Sim horse, Vector3 spot)
        {
            try
            {
                if (horse == null || !horse.IsHorse || spot == Vector3.Invalid || HsgWay(horse, spot, 3f)) return spot;
                if (horse == sHsgNapper) sHsgNapCut++;  // the harness check's horse; null in play
                if (!ShortcutOn("horsenapspot")) { PatchCounters()[kHsgNap]++; return spot; }
                PatchCounters()[kHsgNap + 1]++;
                return Vector3.Invalid;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { HsgError("horsenapspot", kHsgNap, e); return spot; }
        }

        public class HsgNapHook
        {
            public static bool JigHook(Sim actor, ref SocialJigOnePerson jig, string modelName, ProductVersion version, Vector3 preferredPosition)
            {
                return JigOrig(actor, ref jig, modelName, version, modelName == "horseNapJig" ? HsgNapSpot(actor, preferredPosition) : preferredPosition);
            }
            public static bool JigOrig(Sim actor, ref SocialJigOnePerson jig, string modelName, ProductVersion version, Vector3 preferredPosition) { return false; } // receives Sim.CreateJigAndRoute's body
        }

        // ---- horsesniff --------------------------------------------------------------------------------------------------

        // Everything EA would draw from (HorseInvestigate.ObjectTest and GetObjectForCommonInteraction), without what is in use.
        static GameObject[] HsgAround(Sim horse)
        {
            List<GameObject> found = new List<GameObject>();
            HsgFind find = (HsgFind)Bind(typeof(HsgFind), null, sHsgFindM);
            find(horse.Position, delegate(GameObject o)
            {
                if (o.IsOutside && o.Level == 0 && o.LotCurrent == horse.LotCurrent && o != horse && o.Parent != horse && !o.InUse) found.Add(o);
                return false;  // EA's search only gathers here
            });
            return found.ToArray();
        }

        // EA's walk to the thing, planned only.
        static bool HsgBeside(Sim horse, GameObject thing)
        {
            Route r = horse.CreateRoute();
            r.SetOption(Route.RouteOption.DoLineOfSightCheckUserOverride, true);
            r.SetOption(Route.RouteOption.OffsetDestinationForLongAnimals, false);
            r.PlanToPointRadialRange(thing, thing.Position, 2f, -1f, RouteDistancePreference.PreferNearestToRouteDestination, RouteOrientationPreference.TowardsObject,
                thing.LotCurrent == null ? 0uL : thing.LotCurrent.LotId, new int[] { thing.RoomId });
            return r.PlanResult.Succeeded();
        }

        // What stands in the way at such a thing, for the log: EA's circle of 2 m may lie in another room (a fence, a wall) or under other things.
        static string HsgShutBy(GameObject thing)
        {
            int same = 0;
            LotLocation at = default(LotLocation);
            for (int k = 0; k < 16; k++)
            {
                World.GetLotLocation(thing.Position + new Vector3(2f * (float)Math.Cos(k * Math.PI / 8), 0f, 2f * (float)Math.Sin(k * Math.PI / 8)), ref at);
                if (at.mRoom == thing.RoomId) same++;
            }
            string near = "";
            int n = 0;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>(thing.Position, 4f))
                if (o != thing && !(o is Lot) && !(o is Sim) && n++ < 6) near += " " + o.GetType().Name + " " + (o.Position - thing.Position).Length().ToString("F1") + " m";
            return thing.GetType().Name + " at " + thing.Position + " room " + thing.RoomId + ", circle in the same room " + same + " of 16, things within 4 m " + n + ":" + near;
        }

        static int sHsgShutSaid;

        // Is it a thing the horse cannot get to? The first five of a game are described in the log.
        static bool HsgShut(Sim horse, GameObject thing)
        {
            if (HsgBeside(horse, thing)) return false;
            if (sHsgShutSaid++ < 5) DiagLine("horsesniff: no way for a horse at " + horse.Position + " to " + HsgShutBy(thing));
            return true;
        }

        // Before EA's Run. False: nothing around can be reached, the idea ends as EA's own does when it finds nothing.
        static bool HsgSniffPick(Sim.HorseInvestigate idea)
        {
            try
            {
                Sim horse = idea.Actor;
                if (horse == null || !ShortcutOn("horsesniff") || sHsgThing.GetValue(idea) != null) return true;
                GameObject[] around = HsgAround(horse);
                int n = around.Length, leftOut = 0;
                for (int draw = 0; draw < 4 && n > 0; draw++)
                {
                    int k = RandomUtil.GetInt(n - 1);
                    GameObject thing = around[k];
                    around[k] = around[--n];
                    if (HsgShut(horse, thing))
                    {
                        leftOut++;
                        if (horse == sHsgSniffer && HsgTestCar(thing)) sHsgCut++;  // the harness check's horse; null in play
                        continue;
                    }
                    sHsgThing.SetValue(idea, thing);
                    if (leftOut > 0) PatchCounters()[kHsgSniff + 1]++;
                    return true;
                }
                if (leftOut > 0) PatchCounters()[kHsgSniff + 1]++;
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { HsgError("horsesniff", kHsgSniff, e); return true; }
        }

        static bool HsgSniffEnd(Sim.HorseInvestigate idea, bool good)
        {
            try
            {
                GameObject thing = sHsgThing.GetValue(idea) as GameObject;
                if (idea.Actor != null && idea.Actor == sHsgSniffer)  // the harness check's horse; null in play
                {
                    sHsgIdeas++;
                    if (good) sHsgGood++;
                    if (!good && thing != null)
                    {
                        sHsgFailed++;
                        if (!thing.HasBeenDestroyed && !HsgBeside(idea.Actor, thing)) sHsgFailedShut++;
                        sHsgFailedAt = thing.GetType().Name;
                    }
                    if (HsgTestCar(thing)) { sHsgBig++; if (!good) sHsgBigFailed++; }
                }
                if (good || thing == null || thing.HasBeenDestroyed || idea.Actor == null || idea.Actor.HasBeenDestroyed || ShortcutOn("horsesniff")) return good;
                if (HsgShut(idea.Actor, thing)) PatchCounters()[kHsgSniff]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { HsgError("horsesniff", kHsgSniff, e); }
            return good;
        }

        public class HsgSniffHook
        {
            public bool RunHook()
            {
                return HsgSniffPick((Sim.HorseInvestigate)(object)this) && HsgSniffEnd((Sim.HorseInvestigate)(object)this, RunOrig());
            }
            public bool RunOrig() { return false; } // receives Sim.HorseInvestigate.Run's body
        }
    }
}
