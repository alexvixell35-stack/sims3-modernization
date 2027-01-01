using System;
using System.Reflection;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12712, both ON by default. No tuning change, nothing new in a save, nobody is moved by us.
    // toddlerstep (EA bug): a Sim with nothing to do who stands in a bad spot (doorway, stairs) gets the order Terrain.RouteAway. EA makes it without a
    //   clicked point, so its point is (0,0,0), on the ground floor. A toddler may only take orders on his own level, so upstairs and in a cellar the order
    //   is refused, and Sim.RunIdleLogic lets him ask a grown Sim to carry him instead, again every 5 minutes. RouteAway.Init is the one place that all its
    //   makers go through (RunIdleLogic, SimRoutingComponent.CreateRouteAway, Film): here the toddler's own place becomes the point.
    //   GetSelfPickedUp.Run asks no one while his last request still waits with a Sim on the lot. Only his own request (nothing ordered for the carrier) is
    //   held back. A player's order to pick him up does not go through this method.
    // farwalk (choice, EA's draw without a distance limit): on an autonomous trip to a community lot EA draws 50 % and then forbids the car, however far it
    //   is: GoToCommunityLot always, VisitCommunityLot only without a front door or when the way to it failed. Lot.PlanToLotEx is called right after the draw: for an unplayed Sim and a lot farther than kFwyFar the car is allowed again, as on every other trip. Which car,
    //   taxi or bicycle, and whether to drive at all, stays with EA. firejobgoal (docs/2001) swaps the same method; the swaps stack in either order.
    //   visitcar (UnseenVisitTrip.cs, docs/584, off) changes the draw itself, only for visits of unseen townspeople, from 30 m. With both on it comes first and
    //   farwalk finds the car allowed. From kFwyFar on farwalk does its work too, for seen Sims and GoToCommunityLot as well.
    public static partial class Fixes
    {
        const int kTdp = 123400;  // toddlers refused the step aside (off) / given their own point (on) / errors / second requests (off) / held back (on)
        const int kFwy = 123410;  // far trips on foot by the draw (off) / car allowed again (on) / errors
        const int kSnrSaved = 123420;  // StairNear.cs: second searches left out after "no destination"
        // Straight line, metres. EA has no number for how far a Sim may walk: Car.GetWorldDrivingMinimumDistance (30 m, visitcar's limit) is the least worth
        // a car. In long runs a walk took about an hour per 100 m, and streets are longer than the straight line: 150 m is about two hours.
        internal const float kFwyFar = 150f;

        static void ApplyToddlerStep()
        {
            Patch(typeof(Terrain.RouteAway), "Init", typeof(TdpHook), "InitHook", "InitOrig");
            Patch(typeof(GetSelfPickedUp), "Run", Type.EmptyTypes, typeof(TdpAskHook), "RunHook", "RunOrig");
            Patch(typeof(Lot), "PlanToLotEx", typeof(FwyHook), "PlanToLotHook", "PlanToLotOrig");
        }

        static int TdpLevel(Vector3 p)
        {
            LotLocation at = LotLocation.Invalid;
            World.GetLotLocation(p, ref at);
            return at.mLevel;
        }

        static void TdpPoint(Terrain.RouteAway way)
        {
            int[] c = PatchCounters();
            try
            {
                Sim s = way.Actor;
                if (s == null || s.SimDescription == null || !s.SimDescription.Toddler || way.Hit.mPoint != Vector3.Empty) return;
                int level = s.Level;
                if (TdpLevel(way.Hit.mPoint) == level) return;  // EA's test lets him
                if (!ShortcutOn("toddlerstep")) { c[kTdp]++; return; }
                Vector3 p = s.Position;
                if (TdpLevel(p) != level) p.y += 0.5f;  // a place exactly at floor height can count as the level below
                way.Hit = InteractionInstance.CreateFakeGameObjectHit(p);
                c[kTdp + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kTdp + 2]++; }
        }

        public class TdpHook
        {
            public void InitHook(ref InteractionInstanceParameters parameters)
            {
                InitOrig(ref parameters);
                TdpPoint((Terrain.RouteAway)(object)this);
            }
            public void InitOrig(ref InteractionInstanceParameters parameters) { } // receives Terrain.RouteAway.Init
        }

        static readonly FieldInfo sTdpCarrier = typeof(GetSelfPickedUp).GetField("mbSetCarrierInstanceParams", kInstAll);

        // How many Sims' queues on his lot hold a request of this toddler, sent by himself, to be picked up.
        static int TdpWaiting(Sim tot)
        {
            int n = 0;
            if (tot.LotCurrent == null) return 0;
            foreach (Sim s in tot.LotCurrent.GetSims())
            {
                if (s.InteractionQueue == null) continue;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                {
                    PostureTransitionProxyInteraction p = i as PostureTransitionProxyInteraction;
                    if (p != null && p.Target == tot && p.InteractionToPushOnTarget is GetSelfPickedUp) n++;
                }
            }
            return n;
        }

        static bool TdpHold(GetSelfPickedUp ask)
        {
            int[] c = PatchCounters();
            try
            {
                if (ask.Actor == null || sTdpCarrier == null || (bool)sTdpCarrier.GetValue(ask) || TdpWaiting(ask.Actor) == 0) return false;
                bool on = ShortcutOn("toddlerstep");
                c[kTdp + (on ? 4 : 3)]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kTdp + 2]++; return false; }
        }

        public class TdpAskHook
        {
            // false is EA's own answer when nobody can be asked
            public bool RunHook() { return !TdpHold((GetSelfPickedUp)(object)this) && RunOrig(); }
            public bool RunOrig() { return false; } // receives GetSelfPickedUp.Run
        }

        // The Sim walks there only because of EA's draw: all that else takes the car away is asked here.
        static bool FwyTrip(Lot lot, Route route)
        {
            if (route == null || route.GetOption(Route.RouteOption.EnablePlanningAsCar) || route.Follower == null) return false;
            Sim s = route.Follower.Target as Sim;
            if (s == null || s.SimDescription == null || !s.IsHuman || !s.SimDescription.ChildOrAbove || IsPlayerSim(s)) return false;
            InteractionInstance now = s.CurrentInteraction;
            if (now == null || !now.Autonomous || now.Target != lot || !(now is VisitCommunityLot || now is GoToCommunityLot)) return false;
            if (lot.IsDivingLot || lot.IsHouseboatLot() || GameUtils.GetCurrentWorld() == WorldName.Egypt) return false;  // EA: no cars for townspeople in Egypt
            if (s.IsInRidingPosture || s.RoutingComponent == null || s.RoutingComponent.RoutingParent != null) return false;
            Sims3.Gameplay.Objects.Hoverboard board = s.GetActiveHoverboard();
            if (board != null && board.UsingHoverboardAlways) return false;
            return FwyDistance(s, lot) > kFwyFar;
        }

        static float FwyDistance(Sim s, Lot lot)
        {
            Vector3 d = lot.GetEntraceTargetPoint() - s.Position;
            d.y = 0f;
            return d.Length();
        }

        static void FwyBefore(Lot lot, Route route)
        {
            int[] c = PatchCounters();
            try
            {
                if (!FwyTrip(lot, route)) return;
                if (!ShortcutOn("farwalk")) { c[kFwy]++; return; }
                route.SetOption(Route.RouteOption.EnablePlanningAsCar, true);
                c[kFwy + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFwy + 2]++; }
        }

        public class FwyHook
        {
            // On the stack this is "Ts3Fixes.Fixes+FwyHook.PlanToLotEx" above "Lot.PlanToLotOrig", also with the switch off. What reads the callers of a
            // plan (UnseenFallbackCore.cs: unseen boat trips; RouteSourcesCore.cs) takes it for Lot.PlanToLotEx: the class name must end in "Hook".
            public RoutePlanResult PlanToLotHook(Route route)
            {
                FwyBefore((Lot)(object)this, route);
                return PlanToLotOrig(route);
            }
            public RoutePlanResult PlanToLotOrig(Route route) { return default(RoutePlanResult); } // receives Lot.PlanToLotEx
        }
    }
}
