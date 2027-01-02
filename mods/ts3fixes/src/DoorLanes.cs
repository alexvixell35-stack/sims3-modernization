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
    // bothwings, horsepush, freelane (docs/12767), ON by default (EA bugs). No tuning change, nothing new in a save. [verified, decompiled; simler90's core has the same bodies]
    //
    // bothwings (Pets): one lane of a two-wing door opens one wing (Door.DoorPortalComponent.OnLaneLocked), but a horse's lane ends lie where the wings meet, so half of it
    //   went through the shut wing. Now the other wing opens too, and closes when EA's own closes. Only at barn doors and double gates, and only for a walker whose lane end
    //   lies between the wings (measured, not assumed). The saved use count (mDoorOpenStates) is never left raised: the wing is opened with EA's Open and the count put back
    //   at once, so a reset, a lost object, a save and load or the switch turned off in the middle leaves nothing to balance. Who holds which wing is known here only.
    //   With that count at 0 EA's Open notes the side (mFirstSideOpened) anew on a wing that stands open, and a gate would close to the wrong side: the old side is kept.
    // horsepush (Pets): DoAdditionalLaneChecks tests the lane ends of the walker's kind, but looks for idle Sims to ask aside at a person's ends, about 1.5 m nearer to the
    //   door. Sims at the horse's own ends are now asked first, with EA's own push, distances and waiting. Door and NonAnimatedDoor have the same code.
    // freelane: a Sim who gets the other lane of an opening because the planned one is taken plans three pieces (PortalRouteThroughAction.DoPortal) and uses them only when all
    //   three succeed. The piece through the opening never does when there is a wall: the way leads through the portal, a portal splits a route, and the plan is asked for
    //   one piece only (engine 0x81BFB7-0x81BFDF: no path). So the Sim kept the lane and walked the taken one, through the other Sim. Now that piece is planned as what it
    //   is, a short straight line through this opening: walls do not count and the opening's own portal is not used. It goes first and in place of EA's; when it fails no other
    //   plan is made (one instead of three). The lane, the door and its lock are those EA has chosen already; the tests after the plans are EA's.
    //
    // Counters: 125340 horses that went through with one wing shut (off) / 125341 other wing opened (on) / 125342 errors / 125343 other wing closed again.
    // 125350 walkers with an idle Sim at their own lane end whom EA does not ask (off) / 125351 asked (on) / 125352 errors.
    // 125360 plans through the other lane that failed (off) / 125361 walks moved to the lane the Sim holds (on) / 125362 errors / 125363 the lane was the planned one, no plans
    // needed (on) / 125364 no plain way through or its end taken, other plans not made (on).
    public static partial class Fixes
    {
        const int kDwlWing = 125340, kDwlPush = 125350, kDwlLane = 125360;
        const float kDwlEnd = 0.5f;  // EA's radius at a lane end

        static readonly FieldInfo sDwlStates = typeof(Door).GetField("mDoorOpenStates", kInstAll);
        static readonly Type sDwlState = typeof(Door).GetNestedType("DoorOpenState", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sDwlUse = sDwlState == null ? null : sDwlState.GetField("mUseCount", kInstAll), sDwlAlarm = sDwlState == null ? null : sDwlState.GetField("mAlarm", kInstAll),
            sDwlFirst = sDwlState == null ? null : sDwlState.GetField("mFirstSideOpened", kInstAll);

        sealed class DwlWing { public Door D; public Sim S; public uint Wing; }
        static readonly List<DwlWing> sDwlWings = new List<DwlWing>();
        static Sim sDwlOther;  // freelane off: this Sim is about to plan through a lane that was not the planned one (for the count only)

        static void ApplyDoorLanes()
        {
            Type door = typeof(Door.DoorPortalComponent);
            if (sDwlStates == null || sDwlUse == null || sDwlAlarm == null || sDwlFirst == null) AppliedLog().Add("bothwings: not found: Door.mDoorOpenStates or its fields");
            else
            {
                Patch(door, "OnLaneLocked", typeof(DwlDoorHook), "LockedHook", "LockedOrig");
                Patch(door, "OnLaneUnlocked", typeof(DwlDoorHook), "UnlockedHook", "UnlockedOrig");
            }
            Patch(door, "DoAdditionalLaneChecks", typeof(DwlDoorHook), "ExtraHook", "ExtraOrig");
            Patch(typeof(NonAnimatedDoor.NonAnimatedDoorPortalComponent), "DoAdditionalLaneChecks", typeof(DwlPlainHook), "ExtraHook", "ExtraOrig");
            Patch(typeof(PortalComponent), "GetPathThroughLane", typeof(DwlLaneHook), "ThroughHook", "ThroughOrig");
            Patch(typeof(PortalRouteThroughAction), "DoPortal", typeof(DwlWalkHook), "DoPortalHook", "DoPortalOrig");
        }

        static bool DwlLeads(Sim s) { return s.Posture is LeadingHorsePosture; }
        static CASAgeGenderFlags DwlKind(Sim s) { return DwlLeads(s) ? CASAgeGenderFlags.SimLeadingHorse : s.SimDescription.AgeGenderSpecies; }

        // ---- bothwings ----

        static object DwlStateOf(Door d, uint wing)
        {
            Array a = sDwlStates.GetValue(d) as Array;
            return a == null || wing >= a.Length ? null : a.GetValue((int)wing);
        }
        static int DwlUses(Door d, uint wing) { object o = DwlStateOf(d, wing); return o == null ? 0 : (int)sDwlUse.GetValue(o); }
        static AlarmHandle DwlClosing(Door d, uint wing) { object o = DwlStateOf(d, wing); return o == null ? AlarmHandle.kInvalidHandle : (AlarmHandle)sDwlAlarm.GetValue(o); }
        static bool DwlIdle(Door d, uint wing) { return DwlUses(d, wing) == 0 && DwlClosing(d, wing) == AlarmHandle.kInvalidHandle; }

        // The side a wing was opened to; EA closes it to the same. -1 = nothing to keep.
        static int DwlOpenedTo(Door d, uint wing) { object o = DwlStateOf(d, wing); return o == null ? -1 : (int)(CommonDoor.tSide)sDwlFirst.GetValue(o); }
        static void DwlKeepSide(Door d, uint wing, int side) { object o = side < 0 ? null : DwlStateOf(d, wing); if (o != null) sDwlFirst.SetValue(o, (CommonDoor.tSide)side); }

        // A note counts only while its horse has a lane of that door.
        static bool DwlHolds(DwlWing w)
        {
            PortalComponent.LaneInfo li;
            return w.D != null && !w.D.HasBeenDestroyed && w.D.PortalComponent != null && w.D.PortalComponent.GetLaneInfo(w.S, out li);
        }
        static bool DwlHeld(Door d, uint wing, Sim but)
        {
            foreach (DwlWing w in sDwlWings) if (w.D == d && w.Wing == wing && w.S != but && DwlHolds(w)) return true;
            return false;
        }

        static bool DwlFront(Slot s) { return s == Door.RoutingSlots.Door0_Front || s == Door.RoutingSlots.Door1_Front; }

        // A large animal (or a Sim who leads one) whose way goes between the two wings of a barn door or double gate: 0 = where a person walks, 0.5 = where the wings meet.
        static bool DwlBetween(Door d, Sim s, PortalComponent.LaneInfo lane)
        {
            if (d == null || s == null || s.SimDescription == null || lane.mLaneSlots == null || lane.mLaneSlots.Length < 2 || lane.mLaneIndex > 1) return false;
            if (!(d is IBarnDoor) && !(d is GateDouble) || d.GetNumDoors() != 2) return false;
            if (!s.IsHorse && !s.SimDescription.IsDeer && !DwlLeads(s)) return false;
            float t = DwlAcross(d, s, lane.mLaneSlots[0], lane.mLaneIndex);
            return t > 0.15f && t < 0.85f;
        }
        static float DwlAcross(Door d, Sim s, Slot start, uint wing)
        {
            bool front = DwlFront(start);
            Slot next = wing == 0u ? (front ? Door.RoutingSlots.Door1_Front : Door.RoutingSlots.Door1_Rear) : (front ? Door.RoutingSlots.Door0_Front : Door.RoutingSlots.Door0_Rear);
            Vector3 mine = d.GetPositionOfSlot(start), way = d.GetPositionOfSlot(next) - mine, at = d.GetPositionOfSlot(start, DwlKind(s), false) - mine;
            float len = way.x * way.x + way.z * way.z;
            return len < 0.01f ? 0f : (at.x * way.x + at.z * way.z) / len;
        }

        // People at a door nobody holds open cost nothing more than this.
        static bool DwlCares(Sim s) { return sDwlWings.Count > 0 || s != null && s.SimDescription != null && (!s.IsHuman || DwlLeads(s)); }

        // Before EA opens a wing we already hold open: it must not play its opening again. Answers the side to keep, -1 = none.
        static int DwlBeforeLock(Door d, Sim s, PortalComponent.LaneInfo lane, bool barred)
        {
            try
            {
                if (sDwlWings.Count == 0 || d == null || barred || !DwlHeld(d, lane.mLaneIndex, s) || !DwlIdle(d, lane.mLaneIndex)) return -1;
                d.PlayOpenAnimation = false;
                return DwlOpenedTo(d, lane.mLaneIndex);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDwlWing + 2]++; return -1; }
        }

        static void DwlAfterLock(Door d, Sim s, PortalComponent.LaneInfo lane, bool barred, int side)
        {
            try
            {
                DwlKeepSide(d, lane.mLaneIndex, side);
                if (barred || !DwlBetween(d, s, lane) || DwlUses(d, lane.mLaneIndex) == 0) return;  // EA opened nothing
                int[] c = PatchCounters();
                if (!ShortcutOn("bothwings")) { c[kDwlWing]++; return; }
                uint other = 1u - lane.mLaneIndex;
                for (int i = sDwlWings.Count - 1; i >= 0; i--) if (sDwlWings[i].D == d && sDwlWings[i].S == s || !DwlHolds(sDwlWings[i])) sDwlWings.RemoveAt(i);
                int old = -1;
                if (DwlHeld(d, other, s) && DwlIdle(d, other)) { d.PlayOpenAnimation = false; old = DwlOpenedTo(d, other); }
                int uses = DwlUses(d, other);
                try { d.Open(other, DwlFront(lane.mLaneSlots[0]) ? CommonDoor.tSide.Front : CommonDoor.tSide.Back); }
                finally { object st = DwlStateOf(d, other); if (st != null) sDwlUse.SetValue(st, uses); DwlKeepSide(d, other, old); }
                DwlWing w = new DwlWing();
                w.D = d; w.S = s; w.Wing = other;
                sDwlWings.Add(w);
                c[kDwlWing + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDwlWing + 2]++; }
        }

        // Also with the switch turned off in the middle. Without a note (a save was loaded while the horse was on its way) the wing is closed as well: EA's own ForceClosed
        // asks a shut wing to close too.
        static void DwlAfterUnlock(Door d, Sim s, PortalComponent.LaneInfo lane, DwlDoorHook part)
        {
            try
            {
                if (d == null || d.HasBeenDestroyed) return;
                bool mine = false;
                for (int i = sDwlWings.Count - 1; i >= 0; i--) if (sDwlWings[i].D == d && sDwlWings[i].S == s) { mine = true; sDwlWings.RemoveAt(i); }
                // someone else went through the wing a horse still needs: EA's timer would shut it
                if (sDwlWings.Count > 0 && DwlHeld(d, lane.mLaneIndex, s) && DwlUses(d, lane.mLaneIndex) == 0 && DwlClosing(d, lane.mLaneIndex) != AlarmHandle.kInvalidHandle)
                {
                    d.RemoveAlarm(DwlClosing(d, lane.mLaneIndex));
                    sDwlAlarm.SetValue(DwlStateOf(d, lane.mLaneIndex), AlarmHandle.kInvalidHandle);
                }
                if (!mine && (s == null || s.HasBeenDestroyed || !ShortcutOn("bothwings") || !DwlBetween(d, s, lane) || part.DwlBarred(s))) return;
                uint other = 1u - lane.mLaneIndex;
                if (!DwlIdle(d, other) || DwlHeld(d, other, s)) return;  // its next user closes it
                CommonDoor.tSide side = DwlFront(lane.mLaneSlots[0]) ? CommonDoor.tSide.Front : CommonDoor.tSide.Back;
                int old = DwlOpenedTo(d, other);
                d.PlayOpenAnimation = false;  // it stands open: only EA's timer for closing is wanted
                d.Open(other, side);
                DwlKeepSide(d, other, old);
                d.Close(other, side);
                PatchCounters()[kDwlWing + 3]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDwlWing + 2]++; }
        }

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
            public void LockedHook(Sim s, LaneInfo lane)
            {
                if (!DwlCares(s)) { LockedOrig(s, lane); return; }
                bool barred = IsPortalLockedForSim(s);
                int side = DwlBeforeLock(Owner as Door, s, lane, barred);
                LockedOrig(s, lane);
                DwlAfterLock(Owner as Door, s, lane, barred, side);
            }
            public void LockedOrig(Sim s, LaneInfo lane) { }  // receives OnLaneLocked's original body

            public void UnlockedHook(Sim s, LaneInfo lane)
            {
                UnlockedOrig(s, lane);
                if (DwlCares(s)) DwlAfterUnlock(Owner as Door, s, lane, this);
            }
            internal bool DwlBarred(Sim s) { return IsPortalLockedForSim(s); }
            public void UnlockedOrig(Sim s, LaneInfo lane) { }  // receives OnLaneUnlocked's original body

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

        // The straight piece through the opening. Null = no such way.
        static Route DwlStraight(PortalComponent pc, GameObject door, Sim s, PortalComponent.LaneInfo lane)
        {
            try
            {
                Route r = pc.ComponentCreateRoute(s);
                if (r == null) return null;
                Vector3 a = door.GetPositionOfSlot(lane.mLaneSlots[0], s.SimDescription.AgeGenderSpecies, false), b = door.GetPositionOfSlot(lane.mLaneSlots[1], s.SimDescription.AgeGenderSpecies, true);
                r.SetOption(Route.RouteOption.CreateSubPaths, false);
                r.SetOption(Route.RouteOption.PassThroughWalls, true);
                r.AddObjectToIgnoreForRoute(door.ObjectId);
                bool had = s.FlagIsSet(Sim.SimFlags.IgnoreClearingForbiddenPortals);  // as the queue at a door does (Sim.cs): the list is emptied before each plan otherwise
                s.FlagSet(Sim.SimFlags.IgnoreClearingForbiddenPortals, true);
                r.AddObjectToForbiddenPortalList(door.ObjectId);
                try { r.PlanToPointFromPoint(a, b); }
                finally
                {
                    if (!had) s.FlagSet(Sim.SimFlags.IgnoreClearingForbiddenPortals, false);
                    r.RemoveObjectFromForbiddenPortalList(door.ObjectId);
                }
                return DwlOk(r) && r.GetNumPaths() == 1u && r.GetPathLength(0u) <= (b - a).Length() * 1.3f + 0.2f ? r : null;  // a way round is not the way through
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDwlLane + 2]++; return null; }
        }

        // At a door, gate or arch the straight piece alone: EA's plan is the one that fails there, so it is not tried as well.
        static Route DwlThrough(GameObject door, Sim s, ref PortalComponent.LaneInfo lane)
        {
            PortalComponent pc = door.PortalComponent;
            return door is CommonDoor && pc.GetPortalObjectType() == PortalObjectType.RouteThroughPortalObject ? DwlStraight(pc, door, s, lane) : pc.GetPathThroughLane(s, ref lane);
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

        // DoPortal's three plans, the one that can fail first. The walk to the lane waits for its plan, as in EA's code.
        static void DwlMove(GameObject door, Sim s, Route route, Vector3 start, ref PortalComponent.LaneInfo lane)
        {
            int[] c = PatchCounters();
            try
            {
                if (lane.mLaneSlots == null || lane.mLaneSlots.Length != 2) return;
                if (DwlPlanned(door, s, start, lane)) { c[kDwlLane + 3]++; return; }
                if (!door.PortalComponent.IsLaneUnobstructed(lane.mLaneSlots, s, true, Route.RouteOption.None)) { c[kDwlLane + 4]++; return; }
                Route through = DwlThrough(door, s, ref lane);
                if (!DwlOk(through)) { c[kDwlLane + 4]++; return; }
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
