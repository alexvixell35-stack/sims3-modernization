using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // horsepush, freelane (docs/12767), ON by default (EA bugs). No tuning change, nothing new in a save. [verified, decompiled; simler90's core has the same bodies]
    //
    // horsepush (Pets): DoAdditionalLaneChecks tests the lane ends of the walker's kind, but looks for idle Sims to ask aside at a person's ends. A horse's ends are the
    //   door's own slots RoutingSlot_Door%i_Horse_*: in front of the same wing, 0.9 m (entry) and 1.2 m (exit; 0.4 m at one end of the 4x1 door) further out than a person's [verified, door model; engine
    //   0x639010]. Sims at the horse's own ends are now asked first, with EA's own push, distances and waiting. Door and NonAnimatedDoor have the same code.
    //   A horse goes through the middle of the one wing EA opens, not between two wings: an earlier switch that opened both was taken out.
    // freelane: a Sim who gets the other lane of an opening because the planned one is taken plans three pieces (PortalRouteThroughAction.DoPortal) and uses them only when all
    //   three succeed. The piece through the opening never does when there is a wall: the way leads through the portal, a portal splits a route, and the plan is asked for
    //   one piece only (engine 0x81BFB7-0x81BFDF: no path). So the Sim kept the lane and walked the taken one, through the other Sim. A plan that ignores walls and the
    //   portal is refused as well (run of 2 Jan 2027). Now that piece is not planned at all: it is laid as a straight line between the two ends of the lane
    //   (InsertCustomPathAtIndex, as EA does at a gangway). The lane, the door and its lock are those EA has chosen already; the tests after the plans are EA's.
    //
    // Counters: 125350 walkers with an idle Sim at their own lane end whom EA does not ask (off) / 125351 asked (on) / 125352 errors.
    // 125360 plans through the other lane that failed (off) / 125361 walks moved to the lane the Sim holds (on) / 125362 errors / 125363 the lane was the planned one, no plans
    // needed (on) / 125364 no line could be laid or the lane's end is taken, other plans not made (on).
    public static partial class Fixes
    {
        const int kDwlPush = 125350, kDwlLane = 125360;
        const float kDwlEnd = 0.5f;  // EA's radius at a lane end

        static Sim sDwlOther;  // freelane off: this Sim is about to plan through a lane that was not the planned one (for the count only)

        static void ApplyDoorLanes()
        {
            Type door = typeof(Door.DoorPortalComponent);
            Patch(door, "DoAdditionalLaneChecks", typeof(DwlDoorHook), "ExtraHook", "ExtraOrig");
            Patch(typeof(NonAnimatedDoor.NonAnimatedDoorPortalComponent), "DoAdditionalLaneChecks", typeof(DwlPlainHook), "ExtraHook", "ExtraOrig");
            Patch(typeof(PortalComponent), "GetPathThroughLane", typeof(DwlLaneHook), "ThroughHook", "ThroughOrig");
            Patch(typeof(PortalRouteThroughAction), "DoPortal", typeof(DwlWalkHook), "DoPortalHook", "DoPortalOrig");
        }

        static bool DwlLeads(Sim s) { return s.Posture is LeadingHorsePosture; }
        static CASAgeGenderFlags DwlKind(Sim s) { return DwlLeads(s) ? CASAgeGenderFlags.SimLeadingHorse : s.SimDescription.AgeGenderSpecies; }

        // ---- horsepush ----

        // The idle Sims at the walker's own lane ends, without those at a person's ends (EA asks them). Null = EA's own rule says nobody is to be asked.
        static List<Sim> DwlInTheWay(GameObject door, Sim s, Slot[] ends)
        {
            try
            {
                if (door == null || s == null || s.SimDescription == null || ends == null || ends.Length < 2 || s.IsHuman && !DwlLeads(s)) return null;
                CASAgeGenderFlags kind = DwlKind(s);
                BlockedStatus a, b;
                door.IsRoutingSlotObstructed(s, ends[0], s, true, Route.RouteOption.None, kind, false, out a);
                if (a > BlockedStatus.BlockedBySim) return null;
                door.IsRoutingSlotObstructed(s, ends[1], s, true, Route.RouteOption.None, kind, true, out b);
                if (b > BlockedStatus.BlockedBySim || a != BlockedStatus.BlockedBySim && b != BlockedStatus.BlockedBySim) return null;
                List<Sim> ask = new List<Sim>();
                DwlAdd(ask, door, s, ends, door.GetPositionOfSlot(ends[0], kind, false));
                DwlAdd(ask, door, s, ends, door.GetPositionOfSlot(ends[1], kind, true));
                return ask.Count == 0 ? null : ask;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDwlPush + 2]++; return null; }
        }

        static void DwlAdd(List<Sim> ask, GameObject door, Sim s, Slot[] ends, Vector3 at)
        {
            LeadingHorsePosture leads = s.Posture as LeadingHorsePosture;
            Vector3 e0 = door.GetPositionOfSlot(ends[0]), e1 = door.GetPositionOfSlot(ends[1]);
            foreach (Sim o in Sims3.Gameplay.Queries.GetObjects<Sim>(at, kDwlEnd))
            {
                if (o == null || o == s || o.HasBeenDestroyed || o.IsRouting || ask.Contains(o) || o.Parent == s || s.Parent == o || leads != null && leads.Horse == o) continue;
                if ((o.Position - e0).Length() < kDwlEnd || (o.Position - e1).Length() < kDwlEnd) continue;
                if (o.SimDescription == null || o.SimRoutingComponent == null || !RoutingComponent.IsSimPushable(s, o)) continue;
                InteractionInstance busy = RoutingComponent.GetPushRelevantInteractionForSim(o);
                if (busy == null || busy is IBePushedCanCancel || busy is SimRoutingComponent.BePushed) ask.Add(o);
            }
        }

        // No catch round the push: it waits.
        static void DwlAsk(GameObject door, Sim s, PortalComponent.LaneInfo lane)
        {
            List<Sim> ask = DwlInTheWay(door, s, lane.mLaneSlots);
            if (ask == null) return;
            bool on = ShortcutOn("horsepush");
            PatchCounters()[on ? kDwlPush + 1 : kDwlPush]++;
            if (on) RoutingComponent.PushSimsStatic(s, ask, SimRoutingComponent.PushSimsAwayDistanceMin, SimRoutingComponent.PushSimsAwayDistanceMax, true, true);
        }

        public class DwlDoorHook : Door.DoorPortalComponent
        {
            public bool ExtraHook(bool preferred, Sim s, LaneInfo lane)
            {
                DwlAsk(Owner, s, lane);
                return ExtraOrig(preferred, s, lane);
            }
            public bool ExtraOrig(bool preferred, Sim s, LaneInfo lane) { return true; }  // receives DoAdditionalLaneChecks' original body
        }

        public class DwlPlainHook : NonAnimatedDoor.NonAnimatedDoorPortalComponent
        {
            public bool ExtraHook(bool preferred, Sim s, LaneInfo lane)
            {
                if (s != null && !s.IsHuman) DwlAsk(Owner, s, lane);  // a Sim who leads a horse is never sent through these
                return ExtraOrig(preferred, s, lane);
            }
            public bool ExtraOrig(bool preferred, Sim s, LaneInfo lane) { return true; }  // receives DoAdditionalLaneChecks' original body
        }

        // ---- freelane ----

        static bool DwlOk(Route r) { return r != null && r.PlanResult.Succeeded(); }

        // The straight piece through the opening, laid and not planned: the engine refuses every plan of one piece through a wall. Null = could not be laid.
        static Route DwlStraight(PortalComponent pc, GameObject door, Sim s, PortalComponent.LaneInfo lane)
        {
            try
            {
                Route r = pc.ComponentCreateRoute(s);
                if (r == null) return null;
                CASAgeGenderFlags kind = s.SimDescription.AgeGenderSpecies;
                Vector3[] ends = { door.GetPositionOfSlot(lane.mLaneSlots[0], kind, false), door.GetPositionOfSlot(lane.mLaneSlots[1], kind, true) };
                return r.InsertCustomPathAtIndex(0u, ends, false, true, PathType.PortalTraversalPath) && r.GetNumPaths() == 1u ? r : null;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDwlLane + 2]++; return null; }
        }

        // At a door, gate or arch the straight piece; elsewhere (stairs, ladders) EA's plan. Null = no way.
        static Route DwlThrough(GameObject door, Sim s, ref PortalComponent.LaneInfo lane)
        {
            PortalComponent pc = door.PortalComponent;
            if (door is CommonDoor && pc.GetPortalObjectType() == PortalObjectType.RouteThroughPortalObject) return DwlStraight(pc, door, s, lane);
            Route r = pc.GetPathThroughLane(s, ref lane);
            return DwlOk(r) ? r : null;
        }

        public abstract class DwlLaneHook : PortalComponent
        {
            // Only counts, for the switch off.
            public Route ThroughHook(Sim sim, ref LaneInfo laneInfo)
            {
                Route r = ThroughOrig(sim, ref laneInfo);
                if (sim != null && sim == sDwlOther) { sDwlOther = null; if (!DwlOk(r)) PatchCounters()[kDwlLane]++; }
                return r;
            }
            public Route ThroughOrig(Sim sim, ref LaneInfo laneInfo) { return null; }  // receives GetPathThroughLane's original body
        }

        // EA's own choice of the planned lane (GetFreeRoutingLane): the start slot nearest to where the route enters.
        static bool DwlPlanned(GameObject door, Sim s, Vector3 start, PortalComponent.LaneInfo lane)
        {
            bool pref = true;
            List<Slot> slots = new List<Slot>();
            foreach (Slot one in door.PortalComponent.GetStartSlotsForApproachingSim(s, start, ref pref)) if (one != Slot.None) slots.Add(one);
            return slots.Count == 0 || door.GetNearestSlot(s, false, start, slots.ToArray()) == lane.mLaneSlots[0];
        }

        static void DwlNote(GameObject door, Sim s, Route route, Vector3 start, PortalComponent.LaneInfo lane)
        {
            try { sDwlOther = s != null && route != null && route.GetNumPaths() > 2 && lane.mLaneSlots != null && lane.mLaneSlots.Length == 2 && !DwlPlanned(door, s, start, lane) ? s : null; }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDwlLane + 2]++; }
        }

        // DoPortal's three pieces, the one through the opening first. The walk to the lane waits for its plan, as in EA's code.
        static void DwlMove(GameObject door, Sim s, Route route, Vector3 start, ref PortalComponent.LaneInfo lane)
        {
            int[] c = PatchCounters();
            try
            {
                if (lane.mLaneSlots == null || lane.mLaneSlots.Length != 2) return;
                if (DwlPlanned(door, s, start, lane)) { c[kDwlLane + 3]++; return; }
                if (!door.PortalComponent.IsLaneUnobstructed(lane.mLaneSlots, s, true, Route.RouteOption.None)) { c[kDwlLane + 4]++; return; }
                Route through = DwlThrough(door, s, ref lane);
                if (through == null) { c[kDwlLane + 4]++; return; }
                Route to = door.PortalComponent.GetPathToLane(s, ref lane);
                if (!DwlOk(to)) return;
                Route on = s.CreateRoute();
                if (on == null) return;
                on.SetOption(Route.RouteOption.CreateSubPaths, false);
                Vector3 exit = door.GetPositionOfSlot(lane.mLaneSlots[1]);
                on.PlanToPointFromPoint(exit, exit + (exit - door.GetPositionOfSlot(lane.mLaneSlots[0])));
                if (!DwlOk(on) || route.GetNumPaths() <= 2) return;
                for (int i = 0; i < 3; i++) route.PopPath();
                route.InsertRouteSubPathsAtIndex(0u, to);
                PathData data = new PathData();
                data.ObjectId = door.ObjectId;
                data.PortalStartPos = start;
                data.PathType = PathType.PortalTraversalPath;
                through.SetPathData(ref data);
                route.InsertRouteSubPathsAtIndex(1u, through);
                route.InsertRouteSubPathsAtIndex(2u, on);
                c[kDwlLane + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kDwlLane + 2]++; }
        }

        public class DwlWalkHook : PortalRouteThroughAction
        {
            // On, and the lane is not the planned one: DwlMove, then EA's rest of DoPortal, statement for statement. Otherwise EA's method.
            public ActionResult DoPortalHook(ref PortalComponent.LaneInfo laneInfo, bool preferredLaneSelected)
            {
                if (preferredLaneSelected || mRoute == null || mRoute.GetNumPaths() <= 2) return DoPortalOrig(ref laneInfo, preferredLaneSelected);
                if (!ShortcutOn("freelane"))
                {
                    DwlNote(mPortalObject, mRoutingSim, mRoute, mPortalStartPos, laneInfo);
                    return DoPortalOrig(ref laneInfo, preferredLaneSelected);
                }
                PreferredLaneSelected = false;
                DwlMove(mPortalObject, mRoutingSim, mRoute, mPortalStartPos, ref laneInfo);
                RouteStartFlags flags = GetDefaultRouteStartFlags();
                CreateAdaptors();
                if (!mRoute.TestShouldUsePortal(mPortalObject) || !mPortalObject.PortalComponent.OnApproachingPortalObject(mRoutingSim))
                {
                    AddFailureExplanation(FailureExplanation.PortalFailure);
                    return ActionResult.Terminate;
                }
                SimSteeringAdaptor steer = SteeringAdaptor as SimSteeringAdaptor;
                if (steer != null) steer.DestinationObstructedEnabled = false;
                if (!mPortalObject.PortalComponent.CanUseUmbrella) Umbrella.PopUmbrellaPostureIfNecessary(mRoutingSim, true);
                Vector3 exit = mPortalObject.GetPositionOfSlot(laneInfo.mLaneSlots[1]);
                if (!World.IsPositionOutside(exit) && mRoutingSim.PopHoverboardPostureIfNecessary())
                {
                    steer = mSteeringAdaptor as SimSteeringAdaptor;
                    Route now = mRoutingSim.RoutingComponent.GetCurrentRoute();
                    if (steer != null && now != null) steer.ForceUpdateWalkStyle(now);
                }
                ActionResult r = PerformRoute(flags);
                if (World.IsPositionOutside(exit)) mRoutingSim.PushHoverboardPostureIfNecessary();
                steer = SteeringAdaptor as SimSteeringAdaptor;
                if (steer != null) steer.DestinationObstructedEnabled = true;
                if (r == ActionResult.Terminate || mKillType == KillType.Cancel || mKillType == KillType.Kill || mKillType == KillType.KillNoStop || mKillType == KillType.RouteFail)
                    mPortalObject.PortalComponent.CancelApproachingPortalObject(mRoutingSim);
                return r;
            }
            public ActionResult DoPortalOrig(ref PortalComponent.LaneInfo laneInfo, bool preferredLaneSelected) { return ActionResult.Terminate; }  // receives DoPortal's original body
        }
    }
}
