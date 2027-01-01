using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Visitors who cannot reach the door (docs/12688). Two switches, both ON by default (EA bugs). No tuning change, nothing new in a save, nobody is moved.
    // [verified, decompiled]
    //   yarddoor       SimRoutingComponent.AboutToPlanRouteCallback bans every door of a home for a Sim who is not greeted there, also a door that only leads from
    //                  the street into a yard without a roof, closed by a fence and a piece of wall with a door. Lot.GetRoomConnectedToOutside lets the front door lie behind such a door, so nobody gets to the
    //                  bell. Here a door with open air on both sides is taken off the ban again. Locks are another rule (CommonDoor.IsAllowedThrough) and stay.
    //   doorfallback   VisitLot.Run and AskToStayOverDescendantHome.Run give up when the places before the front door cannot be walked to, although the guest stands on
    //                  the lot and the visit begins without a bell at a home that has no door. Here it begins in the same way. He is not greeted by it and waits outside.
    public static partial class Fixes
    {
        const int kYdr = 122560, kDfbdok = 122570;  // plans with a yard door banned (off) / opened (on) / errors; visits given up (off) / begun (on) / errors
        static readonly FieldInfo sDfbdokFollow = typeof(VisitLot).GetField("mFollowers", kInstAll), sDfbdokStay = typeof(AskToStayOverDescendantHome).GetField("mFollowers", kInstAll);
        static readonly MethodInfo sDfbdokSeen = typeof(RomanceVisibilityState).GetMethod("UpdateRomanceVisibilityForInvitation", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly MethodInfo sDfbdokFound = typeof(VisitLot).GetMethod("TriggerSimFound", kInstAll);
        delegate void DfbdokSeenFn(Sim visitor, Lot lot);
        delegate void DfbdokFoundFn(ulong simID);

        static void ApplyYardDoor()
        {
            Patch(typeof(SimRoutingComponent), "AboutToPlanRouteCallback", new Type[] { typeof(Route), typeof(string), typeof(Vector3) }, typeof(YdrPlanHook), "PlanHook", "PlanOrig");
        }

        // ---- yarddoor ----------------------------------------------------------------------------------------------------

        sealed class YdrLot { public long At; public List<ObjectGuid> Doors; }

        static readonly Dictionary<ulong, YdrLot> sYdrLots = new Dictionary<ulong, YdrLot>();

        // Open air on both sides, by the same rooms EA's own test of a yard reads.
        internal static bool YdrOpen(int[] light) { return light != null && light.Length >= 2 && light[0] == 0 && light[1] == 0; }

        // The yard doors of a home, null when it has none. Looked up again after 10 game minutes.
        static List<ObjectGuid> YdrDoors(Lot lot)
        {
            long now = SimClock.TicksAdvanced;
            YdrLot e;
            if (sYdrLots.TryGetValue(lot.LotId, out e) && now >= e.At && now - e.At < SimClock.ConvertToTicks(10f, TimeUnit.Minutes)) return e.Doors;
            e = new YdrLot();
            e.At = now;
            foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
                if (!(d is IElectronicGate) && !(d is IAmNotAFrontDoor) && YdrOpen(d.GetRoomConnections(eRoomDefinition.LightBlocking)))
                {
                    if (e.Doors == null) e.Doors = new List<ObjectGuid>();
                    e.Doors.Add(d.ObjectId);
                }
            sYdrLots[lot.LotId] = e;
            return e.Doors;
        }

        // The Sims for whom EA closes the doors of this home.
        static bool YdrStranger(Route r, Sim s, Lot lot)
        {
            return lot != null && lot.IsResidentialLot && !r.IgnoreGreetedStatusOnLot && !lot.IsResidentialOwnedBy(s) && !s.IsGreetedOnLot(lot);
        }

        static void YdrLet(Route r, Lot lot)
        {
            List<ObjectGuid> doors = YdrDoors(lot);
            if (doors == null) return;
            if (!ShortcutOn("yarddoor")) { PatchCounters()[kYdr]++; return; }
            foreach (ObjectGuid d in doors) r.RemoveObjectFromForbiddenPortalList(d);
            PatchCounters()[kYdr + 1]++;
        }

        static void YdrAfter(Route r, Vector3 point)
        {
            try
            {
                Sim s = r.Follower == null ? null : r.Follower.Target as Sim;
                // with this flag the list holds doors somebody banned on purpose, and EA does not empty it
                if (s == null || s.FlagIsSet(Sim.SimFlags.IgnoreClearingForbiddenPortals)) return;
                Lot here = s.LotCurrent;
                if (YdrStranger(r, s, here)) YdrLet(r, here);
                LotLocation at = LotLocation.Invalid;
                Lot goal = LotManager.GetLot(World.GetLotLocation(point, ref at));
                if (goal != here && YdrStranger(r, s, goal)) YdrLet(r, goal);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kYdr + 2]++; }
        }

        public class YdrPlanHook
        {
            public static void PlanHook(Route r, string routeType, Vector3 point) { PlanOrig(r, routeType, point); YdrAfter(r, point); }
            public static void PlanOrig(Route r, string routeType, Vector3 point) { } // receives SimRoutingComponent.AboutToPlanRouteCallback
        }

        // ---- doorfallback ------------------------------------------------------------------------------------------------

        static void ApplyDoorFallback()
        {
            if (sDfbdokFollow == null || sDfbdokStay == null) { AppliedLog().Add("doorfallback: not found: mFollowers"); return; }
            Patch(typeof(VisitLot), "Run", Type.EmptyTypes, typeof(DfbdokVisitHook), "RunHook", "RunOrig");  // on top of VisitLotHook (visitlot), which only acts before the walk
            Patch(typeof(AskToStayOverDescendantHome), "Run", Type.EmptyTypes, typeof(DfbdokStayHook), "RunHook", "RunOrig");
        }

        // Only a failed walk: no cancel, no other order, no object in use.
        internal static bool DfbdokWalkOnly(ExitReason why) { return (why & ExitReason.RouteFailed) != 0 && (why & ~(ExitReason.RouteFailed | ExitReason.FailedToStart)) == 0; }

        // Is the way to the door shut by the player: the front door itself, a door in the open, or any electronic gate that is not open?
        static bool DfbdokShut(Lot lot, Sim s, Door front)
        {
            if (!front.IsAllowedThrough(s)) return true;
            foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
            {
                if (d == front) continue;
                IElectronicGate gate = d as IElectronicGate;
                if (gate != null && !gate.IsOpen) return true;
                if (YdrOpen(d.GetRoomConnections(eRoomDefinition.LightBlocking)) && !d.IsAllowedThrough(s)) return true;
            }
            return false;
        }

        // Sent away, leaving, or with a host in the yard already. A guest gets his visit when he sets foot on the lot, so having one says nothing.
        // pastHosts: EA's second visit after the chat in the yard could not be walked to (HostOutside.FailedToInteractWithHost) leaves that state standing.
        static bool DfbdokLeaving(Sim s, Lot lot, bool pastHosts)
        {
            VisitSituation v = VisitSituation.FindVisitSituationInvolvingGuest(s);
            if (v != null)
            {
                if (v.Lot != lot || v.Reason != VisitSituation.GuestLeaveReason.None || !pastHosts && v.IsInStateHostOutside()) return true;
                string state = v.Child == null ? "" : v.Child.GetType().Name;
                if (state == "Farewell" || state == "TimeForGuestToLeave" || state == "GuestBehavingInappropriately" || state == "GuestLeavesAfterWaitingTooLong" || state == "VisitorWantsToComeIn") return true;
            }
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is GoHome) return true;
            return false;
        }

        // null: the visit may begin in the open. Else why not, for the check.
        // visited: Sim.LastVisitedSomeone before EA's Run; EA sets it when the visit begins, and Run also answers false after a call box or when the step back from the door fails.
        static string DfbdokWhyNot(Sim s, Lot lot, bool pastHosts, long visited)
        {
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) return "no Sim";
            if (s.LastVisitedSomeone.Ticks != visited) return "begun already";
            if (lot == null || s.LotCurrent != lot || !lot.IsResidentialLot || lot.Household == null || lot.HasVirtualResidentialSlots) return "not on the lot of a home";
            if (!DfbdokWalkOnly(s.ExitReason)) return "ended by " + s.ExitReason;
            if (s.IsPerformingAService || NpcParty.TryGetNpcPartyOnLot(lot) != null) return "service or party";
            Door front = lot.FindFrontDoor();
            if (front == null) return "no front door";
            if (DfbdokShut(lot, s, front)) return "shut by a lock or gate";
            return DfbdokLeaving(s, lot, pastHosts) ? "leaving, waiting or met" : null;
        }

        static bool DfbdokMay(Sim s, Lot lot, bool pastHosts, long visited)
        {
            try
            {
                if (DfbdokWhyNot(s, lot, pastHosts, visited) != null) return false;
                if (ShortcutOn("doorfallback")) return true;
                PatchCounters()[kDfbdok]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDfbdok + 2]++; }
            return false;
        }

        static void DfbdokClear(Sim s)
        {
            s.RemoveExitReason(ExitReason.RouteFailed);
            s.RemoveExitReason(ExitReason.FailedToStart);
        }

        // RunHook's frame is saved with the Sim during the whole walk, so it holds numbers only; all else is in Begin, which never waits.
        public class DfbdokVisitHook : VisitLot
        {
            public bool RunHook()
            {
                long visited = Actor.LastVisitedSomeone.Ticks;
                return RunOrig() || Begin(this, visited);
            }

            static bool Begin(DfbdokVisitHook v, long visited)
            {
                // the day care's own visit greets on arrival and has its own way on after a failed walk
                if ((object)v is DaycareTransportSituation.VisitLotAndWaitForDaycareGreeting || !DfbdokMay(v.Actor, v.Target, v.IgnoreOutdoorHosts, visited)) return false;
                try
                {
                    // the end of EA's Run
                    Sim a = v.Actor;
                    List<Sim> with = sDfbdokFollow.GetValue(v) as List<Sim>;
                    Lot.ValidateFollowers(with);
                    v.SimArrivedAtLot(with);
                    if (!GroupingSituation.DoesGroupingSituationExistForFamily(a)) GroupingSituation.StartGroupingSitatuationWithFollowers(a, with);
                    Sim.RemoveGoHomeInteractions(a, false);
                    if (with != null) foreach (Sim f in with) Sim.RemoveGoHomeInteractions(f, false);
                    if (sDfbdokSeen != null) ((DfbdokSeenFn)Bind(typeof(DfbdokSeenFn), null, sDfbdokSeen))(a, v.Target);  // bind-ok: EA's internal static, not hooked
                    VisitLot.Definition def = v.InteractionDefinition as VisitLot.Definition;
                    if (def != null && def.mSimFinderActorID != 0 && sDfbdokFound != null)
                        ((DfbdokFoundFn)Bind(typeof(DfbdokFoundFn), v, sDfbdokFound))(def.mSimFinderActorID);  // bind-ok: EA's private method, not hooked
                    DfbdokClear(a);
                    PatchCounters()[kDfbdok + 1]++;
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDfbdok + 2]++; return false; }
            }
            public bool RunOrig() { return false; } // receives VisitLot.Run
        }

        public class DfbdokStayHook : AskToStayOverDescendantHome
        {
            public bool RunHook()
            {
                long visited = Actor.LastVisitedSomeone.Ticks;
                return RunOrig() || Begin(this, visited);
            }

            static bool Begin(DfbdokStayHook v, long visited)
            {
                if (!DfbdokMay(v.Actor, v.Target, v.IgnoreOutdoorHosts, visited)) return false;
                try
                {
                    Sim a = v.Actor;
                    VisitSituation visit = VisitSituation.FindVisitSituationInvolvingGuest(a);
                    if (visit != null) visit.IsVisitingDescendants = true;
                    v.SimArrivedAtLot(sDfbdokStay.GetValue(v) as List<Sim>);
                    Sim.RemoveGoHomeInteractions(a, false);
                    DfbdokClear(a);
                    PatchCounters()[kDfbdok + 1]++;
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDfbdok + 2]++; return false; }
            }
            public bool RunOrig() { return false; } // receives AskToStayOverDescendantHome.Run
        }
    }
}
