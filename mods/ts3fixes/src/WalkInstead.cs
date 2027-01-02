using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // outwithouthorse (docs/12757), ON by default (EA bug, Pets). No tuning change, nothing new in a save. [verified, decompiled]
    //
    // VisitCommunityLot, VisitLot and GoHome add a rideable own horse to the trip of a Sim nobody plays (HorseManager.NpcShouldRideHorse). When the horse cannot
    // walk to the place where the rider would mount, GoHereWithSituation takes the rider out; she leads, so the whole trip ends and DoRouteWithFollowers answers
    // false. EA has a second try in all three orders, but with the same list: the same horse, the same failure.
    //
    // Fix: after such a failure the horses are taken out of the order's own list, so EA's next try goes on foot or by car. Where the failed try was EA's last one
    // (a community lot without a front door) the way is planned once more here, as EA plans it, also by way of the lot's building. Without such a way nothing is
    // changed. The horse stays where it is, nobody is moved.
    // Left alone: played Sims, a rider who sits on the horse, a cancel or another order waiting, a way that could not be planned at all, a Sim who has left the lot.
    //
    // Counters: 125100 failed trips left to EA (off) / 125101 trips tried again without the horse (on) / 125102 errors / 125103 EA's last try, planned once more here.
    public static partial class Fixes
    {
        const int kWih = 125100;

        static readonly FieldInfo sWihTown = typeof(VisitCommunityLot).GetField("mFollowers", kInstAll), sWihVisit = typeof(VisitLot).GetField("mFollowers", kInstAll);

        // A cancel, a more urgent order, an interruption. A failed mount leaves RouteFailed or SynchronizationFailed, or nothing.
        const ExitReason kWihStop = (ExitReason.CancelExternal & ~ExitReason.SynchronizationFailed) | ExitReason.SuspensionRequested | ExitReason.MoodFailure;

        // FollowVeh.cs swaps the same method in main and goes on top of this one: it hands on the order's own list unless a follower was deleted.
        static void ApplyWalkInstead()
        {
            if (sWihTown == null || sWihVisit == null) { AppliedLog().Add("outwithouthorse: not found: mFollowers"); return; }
            Patch(typeof(SimRoutingComponent), "DoRouteWithFollowers",
                new Type[] { typeof(Route), typeof(List<Sim>), typeof(GoHereWithSituation.OnFailBehavior), typeof(Vector3) },
                typeof(WihRouteHook), "WihHook", "WihOrig");
        }

        public class WihRouteHook : SimRoutingComponent
        {
            public bool WihHook(Route r, List<Sim> followers, GoHereWithSituation.OnFailBehavior failBehavior, Vector3 teleportLocation)
            {
                Lot from = WihFrom(OwnerSim, r, followers);  // null: not such a trip
                if (WihOrig(r, followers, failBehavior, teleportLocation)) return true;
                Route again;  // null: EA tries again itself
                return from != null && WihLeaveHorse(OwnerSim, from, r, followers, out again) && again != null && WihOrig(again, followers, failBehavior, teleportLocation);
            }
            public bool WihOrig(Route r, List<Sim> followers, GoHereWithSituation.OnFailBehavior failBehavior, Vector3 teleportLocation) { return false; } // receives SimRoutingComponent.DoRouteWithFollowers' body
        }

        // The list of the order that is running, when it is one of the three; else null.
        static List<Sim> WihList(InteractionInstance order)
        {
            GoHome home = order as GoHome;
            if (home != null) return home.SimFollowers;
            if (order is VisitCommunityLot) return sWihTown.GetValue(order) as List<Sim>;
            return order is VisitLot ? sWihVisit.GetValue(order) as List<Sim> : null;
        }

        static bool WihOwnHorse(Sim rider, Sim s) { return s != null && !s.HasBeenDestroyed && s.IsHorse && s.Household != null && s.Household == rider.Household && !s.IsInBeingRiddenPosture; }

        // Before the trip: the lot she starts from, when EA's code has put an own horse in the list of an unplayed rider's trip to another lot.
        static Lot WihFrom(Sim rider, Route r, List<Sim> followers)
        {
            try
            {
                if (followers == null || followers.Count == 0 || r == null || rider == null || !rider.IsHuman || IsPlayerSim(rider) || rider.IsInRidingPosture) return null;
                bool horse = false;
                for (int i = 0; i < followers.Count; i++) if (WihOwnHorse(rider, followers[i])) horse = true;
                if (!horse) return null;
                InteractionInstance order = rider.CurrentInteraction;
                if (order == null || !ReferenceEquals(WihList(order), followers) || order.Target == null || order.Target.LotCurrent == rider.LotCurrent) return null;
                if (!r.PlanResult.Succeeded() || rider.Autonomy.SituationComponent.InSituationOfType(typeof(GoHereWithSituation))) return null;  // then nobody tried to mount
                return rider.LotCurrent;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWih + 2]++; return null; }
        }

        // After the failed trip. True: the horses are out of the list and another try follows, EA's own or the one in 'again'.
        static bool WihLeaveHorse(Sim rider, Lot from, Route failed, List<Sim> followers, out Route again)
        {
            again = null;
            try
            {
                if (rider == null || rider.HasBeenDestroyed || rider.LotCurrent != from || rider.IsInRidingPosture || (rider.ExitReason & kWihStop) != ExitReason.None) return false;
                InteractionInstance order = rider.CurrentInteraction;
                if (order == null || order.Cancelled || !ReferenceEquals(WihList(order), followers)) return false;
                int n = 0;
                for (int i = 0; i < followers.Count; i++) if (WihOwnHorse(rider, followers[i])) n++;
                if (n == 0) return false;
                if (ReferenceEquals(order, sWihOrder)) sWihFails++;  // the harness check's own order; null in play
                if (!ShortcutOn("outwithouthorse")) { PatchCounters()[kWih]++; return false; }
                // EA sets DoRouteFail to false for every try but its last.
                if (failed.DoRouteFail)
                {
                    again = WihAgain(rider, order);
                    if (again == null) return false;  // no way without the horse either: EA's failure stays as it is
                }
                // EA's grouping takes no pets (CanStartGroupingSituation), so the list is all there is to change.
                for (int i = followers.Count - 1; i >= 0; i--) if (WihOwnHorse(rider, followers[i])) followers.RemoveAt(i);
                rider.RemoveExitReason(ExitReason.RouteFailed | ExitReason.SynchronizationFailed);
                PatchCounters()[kWih + 1]++;
                if (again != null) PatchCounters()[kWih + 3]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWih + 2]++; return false; }
        }

        // The way of EA's last try once more, planned as EA plans it in that order. Null: there is none.
        static Route WihAgain(Sim rider, InteractionInstance order)
        {
            Lot to = order.Target as Lot;
            if (to == null) return null;
            bool town = order is VisitCommunityLot;
            Route r = rider.CreateRoute();
            if (order is GoHome) { r.SetOption(Route.RouteOption.EnableWaterPlanning, true); to.PlanToLot(r); }
            else
            {
                if (town)
                {
                    if (order.Autonomous && !RandomUtil.RandomChance(Lot.ChanceOfGoingToCommunityLotByCar)) r.SetOption(Route.RouteOption.EnablePlanningAsCar, false);
                    r.SetRouteMetaType(Route.RouteMetaType.GoCommunityLot);
                    if (to.GetMetaAutonomyVenueType() == MetaAutonomyVenueType.Diving && rider.SimDescription.IsMermaid && rider.LotCurrent != null && rider.LotCurrent.IsHouseboatLot())
                        r.SetOption2(Route.RouteOption2.EnablePlanningAsBoat, true);
                }
                to.PlanToLotEx(r);
            }
            if (r.PlanResult.Succeeded()) return r;
            return town ? WihByBuilding(rider, to) : null;
        }

        // VisitCommunityLot: a lot that cannot be reached as a lot is reached by way of its building (Shell).
        static Route WihByBuilding(Sim rider, Lot to)
        {
            Shell[] all = to.GetObjects<Shell>();
            for (int i = 0; i < all.Length; i++)
            {
                Route r = all[i].GetRouteToShell(rider);
                if (r.PlanResult.Succeeded()) return r;
            }
            return null;
        }
    }
}
