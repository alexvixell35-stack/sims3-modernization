using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Three EA bugs of the firefighter emergencies (Ambitions), found with firerescuecount (docs/2001 §6-§8). One switch per
    // bug, each with a household variant, all off by default; the hooks install only when the switch or its hh variant is
    // True at load (ApplyTuned). Rules in FireLeadsCore.cs.
    //
    // fireplacesim / fireplacesimhh (docs/2001 §6). [verified, decompiled] FirefighterEmergencySituation.PlaceSimTaskFunction
    // (a OneShotFunctionTask the situation's constructor starts) asks World.FindPlacesOnRoad for one sidewalk spot per Sim on
    // the lot (a large fire; on failure one spot, the lot's entry point) and moves each bystander to the spot of its index in
    // the lot's Sim list. Its fallback for "fewer spots than Sims" tests `i > posResults.Length`, so the Sim at index
    // posResults.Length reads posResults[Length]: IndexOutOfRangeException. OneShotFunctionTask.Simulate swallows it: that Sim
    // and every later one are never moved or listed as victims, and SetState(new Panic(this)) never runs, so no victim gets
    // Panic (trapped Sims idle in their room; a reset no longer re-pushes Panic, OnReset tests Child is Panic).
    // FindPlacesOnRoad returns exactly the requested count when it succeeds, so the bug needs it to fail (one spot), and
    // the Sim at index 1 of the lot's list to be a bystander (EA skips victims and firefighters before the test; if it
    // skips index 1, every later Sim gets EA's fallback and nothing throws).
    // Fix: the same task body with the intended test (i >= spots: spot 0 + FindGoodLocationInSameRoom, EA's own fallback).
    // Sims EA reaches before its throw are handled exactly as EA does. From the throw on, a household / selected Sim is
    // moved only with fireplacesimhh (else left where it stands; EA moves none).
    // Counters [9734] place tasks run by the hook, [9735] Sims placed by the fallback from EA's throw on, [9736] household Sims
    // left in place, [9737] errors.
    //
    // firerubblereuse / firerubblereusehh (docs/2001 §7). [verified, decompiled] Panic.AddSimInteractionOnReset (from
    // FirefighterEmergencySituation.OnReset) calls AddRubbleTrappedPerson for a TrappedUnderRubble victim, which creates a new
    // fireRubblePile where the reset left the Sim and adds it to RubblePiles; the old pile stays there with the same Sim (its
    // dig progress, its interaction). RubbleTrapped.Run puts the Sim on every pile of its in turn (the last wins). Two piles,
    // two digs, each completes a TrappedRubble task (firecount counts the second once, docs/868).
    // Fix: when the situation still holds a pile in the world for the Sim, AddRubbleTrappedPerson does what EA does after the
    // pile is made (CancelAllInteractions, ForceSituationSpecificInteraction RubbleTrapped with EA's own done callback) without
    // making a new one; RubbleTrapped.Run then puts the Sim back on its pile (EA's own SetPosition). Household Sims only with
    // firerubblereusehh. Counters [9738] piles reused, [9739] household Sims left to EA, [9740] would (switch off), [9741] errors.
    //
    // firejobgoal / firejobgoalhh (docs/2001 §8). [verified, decompiled] A lot plan whose LotDestination (Route.PlanToLotCore:
    // any point of the lot, chosen natively) lands behind a door the fire job locked (tLock.Nobody) fails with
    // FailedBecauseDestinationPortalLocked. Two EA paths plan that way:
    // - the firefighter's own trip: GoToOccupationJobLocation pushes the job's RespondToEmegency, whose Run plans
    //   Lot.PlanToLot (straight to PlanToLotCore, EnablePlanningAsCar) after SetupTasks has locked the rooms;
    // - VisitLot (and others) plan Lot.PlanToLotEx: the lot's entry points first (room 0), else PlanToLotCore.
    // Player's log: the firefighter's route made 81 such Plans in ~185 ticks (goals in room 16 behind locked portal 14>16)
    // before one got through. A route's in-place Route.Replan (SimRoutingComponent.DoRoute) reuses its LotDestination too, but
    // the player's failures were Plans, so Replan is not hooked (it is every route's).
    // Fix: when Lot.PlanToLot or Lot.PlanToLotEx returns FailedBecauseDestinationPortalLocked, the same route is replanned to
    // the outside of the lot's front door (EA's RouteToDoor wantToBeOutside destination: outdoor-side room or room 0), else to
    // the lot's entrance point in room 0; both fail -> EA's own plan again, EA's result. An ordinary route: no teleport, no
    // door unlocked. The player's firefighter is a household Sim: firejobgoalhh. Counters [9742] locked-goal plans seen,
    // [9743] replanned to the front door, [9744] replanned to the entrance point, [9745] both failed (EA's result kept), [9746]
    // would (switch off), [9747] errors.
    public static partial class Fixes
    {
        const int kFpsRun = 9734, kFpsFallback = 9735, kFpsHhKept = 9736, kFpsErr = 9737, kFpsWould = 20960;
        const int kFrrReuse = 9738, kFrrHhEa = 9739, kFrrWould = 9740, kFrrErr = 9741;
        const int kFjgSeen = 9742, kFjgDoor = 9743, kFjgEntrance = 9744, kFjgFailed = 9745, kFjgWould = 9746, kFjgErr = 9747;

        const BindingFlags kFleadAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sFlPanic = typeof(FirefighterEmergencySituation).GetNestedType("Panic", BindingFlags.NonPublic);
        static readonly FieldInfo sFpsTask = typeof(FirefighterEmergencySituation).GetField("mPlaceSimTask", kFleadAll);
        static readonly MethodInfo sFrrDone = sFlPanic == null ? null : sFlPanic.GetMethod("InteractionRubbleTrappedDone", kFleadAll);
        static readonly FieldInfo sFlEntryPnts = typeof(Lot).GetField("mLotEntryPnts", kFleadAll);
        static bool sFpsInstalled, sFrrInstalled, sFjgInstalled;
        static string sFlProbe = "probe not run";

        static void ApplyFireLeads()
        {
            if (Instantiator.kFirePlaceSim || Instantiator.kFirePlaceSimHh)
            {
                if (sFlPanic == null || sFpsTask == null) AppliedLog().Add("fireplacesim: members not found (Panic / mPlaceSimTask), not patched");
                else
                {
                    Patch(typeof(FirefighterEmergencySituation), "PlaceSimTaskFunction", typeof(FpsHook), "PlaceHook", "PlaceOrig");
                    sFpsInstalled = EpSwapCount(typeof(FpsHook)) >= 1;
                    TunedLog("kFirePlaceSim", sFpsInstalled, "fireplacesim hook");
                }
            }
            if (Instantiator.kFireRubbleReuse || Instantiator.kFireRubbleReuseHh)
            {
                if (sFlPanic == null || sFrrDone == null) AppliedLog().Add("firerubblereuse: members not found (Panic / InteractionRubbleTrappedDone), not patched");
                else
                {
                    Patch(sFlPanic, "AddRubbleTrappedPerson", typeof(FrrHook), "AddHook", "AddOrig");
                    sFrrInstalled = EpSwapCount(typeof(FrrHook)) >= 1;
                    TunedLog("kFireRubbleReuse", sFrrInstalled, "firerubblereuse hook");
                }
            }
            if (Instantiator.kFireJobGoal || Instantiator.kFireJobGoalHh)
            {
                Patch(typeof(Lot), "PlanToLotEx", typeof(FjgHook), "PlanHook", "PlanOrig");
                Patch(typeof(Lot), "PlanToLot", new Type[] { typeof(Route) }, typeof(FjgLotHook), "PlanLotHook", "PlanLotOrig");
                sFjgInstalled = EpSwapCount(typeof(FjgHook)) >= 1 && EpSwapCount(typeof(FjgLotHook)) >= 1;
                TunedLog("kFireJobGoal", sFjgInstalled, "firejobgoal hook");
            }
        }

        // ---- fireplacesim ----
        public class FpsHook
        {
            public void PlaceHook()
            {
                FirefighterEmergencySituation me = (FirefighterEmergencySituation)(object)this;
                if (!ShortcutOn("fireplacesim") && !ShortcutOn("fireplacesimhh"))
                {
                    // Switch off at runtime: count the case (read-only, one road search per large fire), then EA's body.
                    try { if (FpsWould(me)) PatchCounters()[kFpsWould]++; }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kFpsErr]++; }
                    PlaceOrig();
                    return;
                }
                FpsRun(me);
            }
            public void PlaceOrig() { }
        }

        // Read-only: whether EA's PlaceSimTaskFunction will throw on this lot (an empty Sim list, or EA's one-spot fallback
        // after a failed road search with a bystander at or past the end of the list). Same road search as EA's.
        static bool FpsWould(FirefighterEmergencySituation me)
        {
            if (me == null || me.Job == null || me.Job.Id != JobId.LargeFires || me.Lot == null) return false;
            List<Sim> list = new List<Sim>(me.Lot.GetSims());
            if (list.Count == 0) return true;
            Vector3[] spots;
            Quaternion[] orient;
            if (!World.FindPlacesOnRoad(list[0].Proxy, new ObjectGuid[0], me.Lot.EntryPoint(), FindPlaceOnRoadOption.FootpathOrSidewalk, (uint)list.Count, 3f, out spots, out orient)
                || spots == null)
                spots = new Vector3[] { me.Lot.EntryPoint() };
            for (int i = 0; i < list.Count; i++)
            {
                Sim sim = list[i];
                if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null) continue;
                if (me.Firefighters != null && me.Firefighters.Contains(sim)) continue;
                if (me.Victims != null && me.Victims.ContainsKey(sim.SimDescription)) continue;
                if (FireLeadsCore.EaThrows(i, spots.Length)) return true;
            }
            return false;
        }

        // EA's PlaceSimTaskFunction with the intended `>=` test and a list-empty guard; the rest as EA has it.
        static void FpsRun(FirefighterEmergencySituation me)
        {
            int[] c = PatchCounters();
            c[kFpsRun]++;
            sFpsTask.SetValue(me, null);
            List<Sim> list = new List<Sim>(me.Lot.GetSims());
            bool place = false;
            Vector3[] spots = null;
            try
            {
                if (me.Job.Id == JobId.LargeFires)
                {
                    place = true;
                    Quaternion[] orient;
                    if (list.Count == 0 || !World.FindPlacesOnRoad(list[0].Proxy, new ObjectGuid[0], me.Lot.EntryPoint(), FindPlaceOnRoadOption.FootpathOrSidewalk, (uint)list.Count, 3f, out spots, out orient)
                        || spots == null || spots.Length == 0)
                        spots = new Vector3[] { me.Lot.EntryPoint() };
                }
                if (list.Count > 0)
                {
                    if (me.Victims == null) me.Victims = new Dictionary<Sims3.Gameplay.CAS.SimDescription, FirefighterEmergencySituation.VictimState>();
                    FirefighterEmergencySituation.VictimState value = me.Job.Id == JobId.GnomeInvasion ? FirefighterEmergencySituation.VictimState.RunToGnome : FirefighterEmergencySituation.VictimState.ConvincedToRun;
                    // EA reads spots[i] for i <= spots.Length, so it throws at the first Sim it reaches at i == spots.Length
                    // (a Sim it skips there, a victim or firefighter, does not throw, and EA then places every later Sim at
                    // its fallback itself). Only Sims from EA's throw on get new behaviour.
                    bool eaStopped = false;
                    for (int i = 0; i < list.Count; i++)
                    {
                        Sim sim = list[i];
                        try
                        {
                            if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null) continue;
                            if (me.Firefighters.Contains(sim) || me.Victims.ContainsKey(sim.SimDescription)) continue;
                            if (place)
                            {
                                int k = FireLeadsCore.Spot(i, spots.Length);
                                if (FireLeadsCore.EaThrows(i, spots.Length)) eaStopped = true;
                                bool move = true;
                                Vector3 position;
                                if (k == FireLeadsCore.Ea)
                                {
                                    position = spots[0];
                                    Vector3 forward = RandomUtil.GetRandomDirXZ();
                                    GlobalFunctions.FindGoodLocationInSameRoom(sim, ref position, ref forward);
                                    if (eaStopped)
                                    {
                                        move = FireLeadsCore.MovePast(IsPlayerSim(sim), ShortcutOn("fireplacesimhh"));
                                        if (move) c[kFpsFallback]++; else c[kFpsHhKept]++;
                                    }
                                }
                                else position = spots[k];
                                if (move)
                                {
                                    sim.SetObjectToReset();
                                    Simulator.Sleep(0u);
                                    sim.SetPosition(position);
                                }
                            }
                            if (sim.LotCurrent == me.Lot && !me.Victims.ContainsKey(sim.SimDescription))
                            {
                                me.Victims.Add(sim.SimDescription, value);
                                sim.AssignRole(me);
                            }
                        }
                        catch (ResetException) { throw; }
                        catch (Exception) { c[kFpsErr]++; }
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFpsErr]++; }
            me.SetState((Situation)Activator.CreateInstance(sFlPanic, new object[] { me }));
            DiagLine("fireplacesim: " + me.Lot.Name + " Sims " + list.Count + ", spots " + (spots == null ? 0 : spots.Length) + ", fallback " + c[kFpsFallback] + ", Panic set");
        }

        // ---- firerubblereuse ----
        public class FrrHook
        {
            public void AddHook(Sim s)
            {
                try { if (FrrReuse(this, s)) return; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFrrErr]++; }
                AddOrig(s);
            }
            public void AddOrig(Sim s) { }
        }

        static GameObject FrrPile(FirefighterEmergencySituation p, Sim s)
        {
            if (p == null || p.RubblePiles == null || s == null) return null;
            foreach (KeyValuePair<GameObject, Sim> kv in p.RubblePiles)
                if (kv.Value == s && kv.Key != null && !kv.Key.HasBeenDestroyed && kv.Key.InWorld) return kv.Key;
            return null;
        }

        static int FrrCount(FirefighterEmergencySituation p, Sim s)
        {
            int n = 0;
            if (p != null && p.RubblePiles != null)
                foreach (KeyValuePair<GameObject, Sim> kv in p.RubblePiles)
                    if (kv.Value == s && kv.Key != null && !kv.Key.HasBeenDestroyed) n++;
            return n;
        }

        static bool FrrReuse(object panic, Sim s)
        {
            if (s == null) return false;
            ChildSituation<FirefighterEmergencySituation> child = panic as ChildSituation<FirefighterEmergencySituation>;
            FirefighterEmergencySituation p = child == null ? null : child.Parent;
            GameObject pile = FrrPile(p, s);
            bool player = IsPlayerSim(s);
            int d = FireLeadsCore.Rubble(ShortcutOn(player ? "firerubblereusehh" : "firerubblereuse"), pile != null, s.Service != null);
            if (d == FireLeadsCore.None) return false;
            if (d == FireLeadsCore.Would)
            {
                PatchCounters()[player && Instantiator.kFireRubbleReuse ? kFrrHhEa : kFrrWould]++;
                return false;
            }
            Callback done = (Callback)Bind(typeof(Callback), panic, sFrrDone);
            s.InteractionQueue.CancelAllInteractions();
            ((Situation)panic).ForceSituationSpecificInteraction(s, s, FirefighterEmergencySituation.RubbleTrapped.Singleton, null, done, done);
            PatchCounters()[kFrrReuse]++;
            DiagLine("firerubblereuse: " + s.FullName + " reset under rubble: kept its pile, no second one");
            return true;
        }

        // ---- firejobgoal ----
        public class FjgHook
        {
            public RoutePlanResult PlanHook(Route route)
            {
                RoutePlanResult r = PlanOrig(route);
                if (r.mType != RoutePlanResultType.FailedBecauseDestinationPortalLocked) return r;
                bool again = false;
                try
                {
                    RoutePlanResult n;
                    if (FjgAfter((Lot)(object)this, route, out n, out again)) return n;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFjgErr]++; again = true; }
                return again ? PlanOrig(route) : r;  // our replans failed: EA's own plan again (its destinations, its result)
            }
            public RoutePlanResult PlanOrig(Route route) { return default(RoutePlanResult); }
        }

        // The firefighter's own trip (RespondToEmegency.Run: Lot.PlanToLot), the same rule.
        public class FjgLotHook
        {
            public RoutePlanResult PlanLotHook(Route route)
            {
                RoutePlanResult r = PlanLotOrig(route);
                if (r.mType != RoutePlanResultType.FailedBecauseDestinationPortalLocked) return r;
                bool again = false;
                try
                {
                    RoutePlanResult n;
                    if (FjgAfter((Lot)(object)this, route, out n, out again)) return n;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFjgErr]++; again = true; }
                return again ? PlanLotOrig(route) : r;  // our replans failed: EA's own plan again (its destination, its result)
            }
            public RoutePlanResult PlanLotOrig(Route route) { return default(RoutePlanResult); }
        }

        // True with res: the route now holds a plan outside the lot's locked rooms. False: keep EA's result (again: our
        // replans changed the route's destinations, so EA's plan must run again).
        static bool FjgAfter(Lot lot, Route route, out RoutePlanResult res, out bool again)
        {
            res = default(RoutePlanResult);
            again = false;
            int[] c = PatchCounters();
            Sim sim = route == null || route.Follower == null ? null : route.Follower.Target as Sim;
            bool player = sim != null && IsPlayerSim(sim);
            int d = FireLeadsCore.Goal(ShortcutOn(player ? "firejobgoalhh" : "firejobgoal"), true, sim != null);
            if (d == FireLeadsCore.None) return false;
            c[kFjgSeen]++;
            if (d == FireLeadsCore.Would) { c[kFjgWould]++; return false; }
            again = true;
            route.SetOption2(Route.RouteOption2.DestinationMustBeOnLand, true);
            Door door = lot.FindFrontDoor();
            if (door != null)
            {
                Vector3 dest = (door.GetPositionOfSlot(Door.RoutingSlots.Door0_Front) + door.GetPositionOfSlot(Door.RoutingSlots.Door0_Rear)) * 0.5f;
                CommonDoor.tSide outdoor = door.GetOutdoorSide();
                int room = door.GetRoomIdOfDoorSide(outdoor);
                Vector3 cone = door.GetPositionOfSlot(Door.RoutingSlots.Door0_Front) - door.GetPositionOfSlot(Door.RoutingSlots.Door0_Rear);
                if (outdoor != CommonDoor.tSide.Front) cone = -cone;
                RoutePlanResult r = route.PlanToPointRadialRange(dest, 0.5f, 3f, cone, Lot.ConeAngleWhenRoutingToDoor, RouteDistancePreference.PreferNearestToRouteDestination,
                    RouteOrientationPreference.NoPreference, lot.LotId, new int[] { room, 0 });
                if (r.Succeeded()) { c[kFjgDoor]++; FjgLine(sim, lot, "the front door"); res = r; return true; }
            }
            RoutePlanResult e = route.PlanToPointRadialRange(lot.GetEntraceTargetPoint(), 0f, 5f, RouteDistancePreference.PreferNearestToRouteOrigin, RouteOrientationPreference.NoPreference, lot.LotId, new int[] { 0 });
            if (e.Succeeded()) { c[kFjgEntrance]++; FjgLine(sim, lot, "the entrance point"); res = e; return true; }
            c[kFjgFailed]++;
            // Who failed both replans, from where (the result line shows the last one): a Sim standing in a locked room of
            // this lot cannot reach either goal, and EA's result is the right one to keep.
            Vector3 at = sim == null ? Vector3.Invalid : sim.Position;
            int from = sim == null ? -1 : World.GetRoomId(at);
            sFjgLastFail = (sim == null ? "?" : sim.FullName) + " onto " + lot.Name + " from " + (sim == null || sim.LotCurrent == null ? "no lot" : sim.LotCurrent == lot ? "this lot" : sim.LotCurrent.Name)
                + ", room " + from + (sim != null && sim.LotCurrent == lot && from != 0 ? FjgRoomLocked(lot, from) ? " (behind locked doors)" : " (doors open)" : "");
            DiagLine("firejobgoal: " + sFjgLastFail + ": both replans failed, EA's plan kept");
            return false;
        }

        static string sFjgLastFail = "none";

        // Whether every door of a room (through its open portals) is locked: the room cannot be left.
        static bool FjgRoomLocked(Lot lot, int room)
        {
            List<int> rooms;
            List<Door> doors = FlRoomDoors(lot, room, out rooms);
            if (rooms.Contains(0)) return false;
            foreach (Door d in doors) if (!d.IsLocked) return false;
            return doors.Count > 0;
        }

        static void FjgLine(Sim sim, Lot lot, string where)
        {
            DiagLine("firejobgoal: " + sim.FullName + " plan onto " + lot.Name + " picked a goal behind a locked door; replanned to " + where);
        }

        // ---- FireLeadsCheck ----
        //   run     the rules through FireLeadsCore: switch off 'verdict: BROKEN' per fix, on 'verdict: FIXED'.
        //   probe   forced repros: a LargeFires job with extra NPCs on the lot (fireplacesim: Panic set?), plans onto that lot
        //           with its entry points hidden for the probe (firejobgoal), an Earthquake job whose rubble victim is reset
        //           (firerubblereuse: piles held for it after the reset).
        //   result  the probe's lines and counters 9734-9747, 20960; also one "<sw> result (switch on|off): would <slot>=n,
        //           fixed <slot>=n, errors <slot>=n, ..." line per fix, written to ts3native.log too.
        public static object FireLeadsCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "fireleads: hooks live place " + sFpsInstalled + " rubble " + sFrrInstalled + " goal " + sFjgInstalled
                + "; place runs " + c[kFpsRun] + " fallback " + c[kFpsFallback] + " hh kept " + c[kFpsHhKept] + " errors " + c[kFpsErr]
                + "; rubble reused " + c[kFrrReuse] + " hh to EA " + c[kFrrHhEa] + " would " + c[kFrrWould] + " errors " + c[kFrrErr]
                + "; goal seen " + c[kFjgSeen] + " door " + c[kFjgDoor] + " entrance " + c[kFjgEntrance] + " failed " + c[kFjgFailed] + " would " + c[kFjgWould] + " errors " + c[kFjgErr] + " (last failed: " + sFjgLastFail + ")";
            if (what == "result")
            {
                // One line per fix, also to ts3native.log (a queue's logRequire reads the log).
                string lp = "fireplacesim result (switch " + (ShortcutOn("fireplacesim") ? "on" : "off") + "): would " + kFpsWould + "=" + c[kFpsWould]
                    + ", fixed " + kFpsFallback + "=" + c[kFpsFallback] + ", errors " + kFpsErr + "=" + c[kFpsErr] + ", hh kept " + kFpsHhKept + "=" + c[kFpsHhKept]
                    + ", runs " + kFpsRun + "=" + c[kFpsRun];
                string lr = "firerubblereuse result (switch " + (ShortcutOn("firerubblereuse") ? "on" : "off") + "): would " + kFrrWould + "=" + c[kFrrWould]
                    + ", fixed " + kFrrReuse + "=" + c[kFrrReuse] + ", errors " + kFrrErr + "=" + c[kFrrErr] + ", hh to EA " + kFrrHhEa + "=" + c[kFrrHhEa];
                string lg = "firejobgoal result (switch " + (ShortcutOn("firejobgoal") ? "on" : "off") + "): would " + kFjgWould + "=" + c[kFjgWould]
                    + ", fixed " + kFjgDoor + "=" + c[kFjgDoor] + ", fixed entrance " + kFjgEntrance + "=" + c[kFjgEntrance] + ", errors " + kFjgErr + "=" + c[kFjgErr]
                    + ", seen " + kFjgSeen + "=" + c[kFjgSeen] + ", failed " + kFjgFailed + "=" + c[kFjgFailed];
                DiagLine(lp);
                DiagLine(lr);
                DiagLine(lg);
                return (sFlProbe == "probe running" || sFlProbe.StartsWith("fl probe (rubble") ? sFlProbe + " (" + sFlStage + ")" : sFlProbe) + " | " + counters
                    + " | " + lp + " | " + lr + " | " + lg;
            }
            if (what == "probe")
            {
                sFlProbe = "probe running";
                sFlStage = "starting";
                return "fireleads probe started " + FlStart(FlProbe);
            }
            if (what != "run") return "fireleads <run|probe|result>";
            bool p = ShortcutOn("fireplacesim"), r = ShortcutOn("firerubblereuse"), g = ShortcutOn("firejobgoal");
            // place: 3 Sims, 2 spots: EA throws at i == 2; the fix places it at the fallback
            bool pOk = FireLeadsCore.EaThrows(2, 2) && FireLeadsCore.Spot(2, 2) == FireLeadsCore.Ea && FireLeadsCore.Spot(1, 2) == 1 && !FireLeadsCore.EaThrows(3, 2);
            string pv = !pOk ? "UNEXPECTED" : !p ? "BROKEN" : sFpsInstalled ? "FIXED" : "RULE-ONLY (no hook)";
            int rd = FireLeadsCore.Rubble(r, true, false);
            string rv = FireLeadsCore.Rubble(r, false, false) != FireLeadsCore.None ? "UNEXPECTED" : rd == FireLeadsCore.Act ? (sFrrInstalled ? "FIXED" : "RULE-ONLY (no hook)") : rd == FireLeadsCore.Would ? "BROKEN" : "UNEXPECTED";
            int gd = FireLeadsCore.Goal(g, true, true);
            string gv = FireLeadsCore.Goal(g, false, true) != FireLeadsCore.None ? "UNEXPECTED" : gd == FireLeadsCore.Act ? (sFjgInstalled ? "FIXED" : "RULE-ONLY (no hook)") : gd == FireLeadsCore.Would ? "BROKEN" : "UNEXPECTED";
            return "fireleads check: fireplacesim (switch " + (p ? "on" : "off") + ") verdict: " + pv + "; firerubblereuse (switch " + (r ? "on" : "off") + ") verdict: " + rv
                + "; firejobgoal (switch " + (g ? "on" : "off") + ") verdict: " + gv + "; " + counters;
        }

        static void FlProbe()
        {
            string a, b;
            try { a = FlProbeFire(); }
            catch (ResetException) { throw; }
            catch (Exception e) { a = "place/goal probe threw " + FlExc(e) + "; place verdict: NOT-REPRODUCED; goal verdict: NOT-REPRODUCED"; }
            sFlProbe = "fl probe (rubble still running): " + a;
            try { b = FlProbeRubble(); }
            catch (ResetException) { throw; }
            catch (Exception e) { b = "rubble probe threw " + FlExc(e) + "; rubble verdict: NOT-REPRODUCED"; }
            sFlProbe = "fl probe: " + a + " | " + b;
        }

        // Up to 8 NPCs (never household / selected) are moved onto the lot before SetupTasks (test aid), so bystanders come
        // early in the lot's Sim list.
        const int kFlCrowd = 8;
        static void FlCrowd(Lot lot)
        {
            int n = 0;
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                if (n >= kFlCrowd) break;
                if (s == null || s.HasBeenDestroyed || !s.InWorld || IsPlayerSim(s) || s.LotCurrent == lot || s.Service != null || s.SimDescription == null
                    || !s.SimDescription.TeenOrAbove || s.SimDescription.IsPet) continue;
                Vector3 p = lot.GetRandomPosition(true, false);
                if (p == Vector3.Invalid) continue;
                s.SetObjectToReset();
                Simulator.Sleep(0u);
                s.SetPosition(p);
                n++;
            }
        }

        // Whether EA's own FindPlacesOnRoad call (the place task's, from the lot's entry point) fails for n Sims.
        static bool FlRoadFails(Sim proxy, Lot l, uint n)
        {
            Vector3[] spots;
            Quaternion[] orient;
            return !World.FindPlacesOnRoad(proxy.Proxy, new ObjectGuid[0], l.EntryPoint(), FindPlaceOnRoadOption.FootpathOrSidewalk, n, 3f, out spots, out orient);
        }

        // fireplacesim forced repro. EA throws only when FindPlacesOnRoad fails (it returns exactly the count asked for
        // otherwise) and the lot's Sim at index 1 is a bystander. The job goes on a lot where EA's call fails (tested first,
        // for 2 Sims, then for 2 + kFlCrowd), with lots whose household is away first (their bystanders, the crowd moved in
        // before setup, then come first in the lot's list). The line says what EA's task met: spots, index 1's role.
        static string FlProbeFire()
        {
            Sim actor = Sim.ActiveActor;
            if (actor == null) return "place: no active Sim; place verdict: NOT-REPRODUCED";
            int tested = 0, fail2 = 0, failMany = 0;
            Dictionary<Lot, int> rank = new Dictionary<Lot, int>();
            foreach (object lo in LotManager.AllLots)
            {
                Lot l = lo as Lot;
                if (l == null || l.IsWorldLot || !l.IsResidentialLot || l.Household == null || l.Household.IsActive || l == actor.LotHome || l.HasVirtualResidentialSlots) continue;
                tested++;
                if (FlRoadFails(actor, l, 2)) { rank[l] = 2; fail2++; }
                else if (FlRoadFails(actor, l, 2 + kFlCrowd)) { rank[l] = 1; failMany++; }
            }
            if (rank.Count == 0)
                return "place: FindPlacesOnRoad found sidewalk spots on all " + tested + " residential lots tested (for 2 and " + (2 + kFlCrowd) + " Sims): EA's throw needs it to fail; place verdict: NOT-REPRODUCED | " + FlProbeGoal();
            string err;
            Lot lot;
            FireFightingJob job = FlMakeJob(JobId.LargeFires, null, FlCrowd, delegate(Lot l) { return rank.ContainsKey(l); },
                delegate(Lot x, Lot y) { int c = rank[y].CompareTo(rank[x]); return c != 0 ? c : FlAtHome(x).CompareTo(FlAtHome(y)); }, out lot, out err);
            string road = "road test: " + tested + " lots, fails for 2 Sims " + fail2 + ", only for " + (2 + kFlCrowd) + " " + failMany;
            if (job == null) return "place: " + road + "; " + err + "; place verdict: NOT-REPRODUCED | " + FlProbeGoal();
            // What EA's task (it runs on the next tick, from the situation's constructor) will meet.
            List<Sim> list = new List<Sim>(lot.GetSims());
            FirefighterEmergencySituation s0 = sFloSituation.GetValue(job) as FirefighterEmergencySituation;
            string at1 = list.Count < 2 ? "none" : s0 == null ? "?" : s0.Firefighters.Contains(list[1]) ? "firefighter" : s0.Victims != null && s0.Victims.ContainsKey(list[1].SimDescription) ? "victim" : "bystander";
            bool fails = FlRoadFails(list.Count > 0 ? list[0] : actor, lot, (uint)Math.Max(1, list.Count));
            int fb0 = PatchCounters()[kFpsFallback];
            for (int i = 0; i < 60; i++) Simulator.Sleep(1);
            FirefighterEmergencySituation s = sFloSituation.GetValue(job) as FirefighterEmergencySituation;
            int sims = 0;
            foreach (Sim x in lot.GetSims()) if (x != null) sims++;
            bool panic = s != null && s.Child != null && s.Child.GetType() == sFlPanic;
            int fb = PatchCounters()[kFpsFallback] - fb0;
            bool expected = fails && at1 == "bystander";
            string v = FireLeadsCore.PlaceVerdict(panic, fb);
            if (!expected && v != "FIXED") v = "NOT-REPRODUCED";
            return "place: " + road + "; job on " + lot.Name + ", Sims on lot " + list.Count + " (now " + sims + "), FindPlacesOnRoad fails " + (fails ? "yes" : "no")
                + ", index 1 " + at1 + ", EA would throw " + (expected ? "yes" : "no") + ", situation " + (s != null ? "yes" : "no") + ", Panic set " + (panic ? "yes" : "no")
                + ", fallback placements " + fb + "; place verdict: " + v + " | " + FlProbeGoal();
        }

        // firejobgoal forced repro: on an occupied residential lot whose point inside (World.LotGetPtInside, the hint EA's
        // PlanToLotCore passes for its LotDestination) is in a room, that room is locked as the fire job locks a trap room
        // (every unlocked door Nobody, through open portals, EA's LockDoorsInRoom rule), the lot's entry points are hidden
        // (so PlanToLotEx falls back to the LotDestination), and an NPC off the lot plans onto it 20 times. Doors and entry
        // points are restored after (test aid).
        static string FlProbeGoal()
        {
            Sim actor = Sim.ActiveActor;
            Lot lot = null;
            int room = 0;
            Vector3 pt = Vector3.Invalid;
            foreach (object lo in LotManager.AllLots)
            {
                Lot l = lo as Lot;
                if (l == null || l.IsWorldLot || !l.IsResidentialLot || l.Household == null || l.Household.IsActive || (actor != null && l == actor.LotHome)
                    || l.HasVirtualResidentialSlots || l == FlJobLotOf(ActiveFireFighter.sActiveJob)) continue;
                Vector3 p = World.LotGetPtInside(l.LotId);
                int r = World.GetRoomId(p);
                List<int> rs;
                if (r != 0 && FlRoomDoors(l, r, out rs).Count > 0 && !rs.Contains(0)) { lot = l; room = r; pt = p; break; }
            }
            if (lot == null || sFlEntryPnts == null) return "goal: no residential lot whose point inside is in a room with doors and no open way out (or no mLotEntryPnts); goal verdict: NOT-REPRODUCED";
            // The NPC farthest from the lot (the firefighter plans from the station or home, across the world).
            Sim npc = null;
            float far = -1f;
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && s.InWorld && !IsPlayerSim(s) && s.LotCurrent != lot && s.Service == null && s.SimDescription != null
                    && s.SimDescription.TeenOrAbove && !s.SimDescription.IsPet)
                {
                    float d = (s.Position - pt).LengthSqr();
                    if (d > far) { far = d; npc = s; }
                }
            if (npc == null) return "goal: no NPC off " + lot.Name + "; goal verdict: NOT-REPRODUCED";
            List<Door> locked = new List<Door>();
            object saved = sFlEntryPnts.GetValue(lot);
            int[] c = PatchCounters();
            int carLocked = 0, carOk = 0, carOther = 0, skipped = 0;
            string planErr = null;
            int nRooms = 0, nLocked = 0, ok = 0, other = 0, rp0 = c[kFjgDoor] + c[kFjgEntrance], seen0 = c[kFjgSeen], failed0 = c[kFjgFailed];
            try
            {
                nRooms = FlLockRoom(lot, room, locked);
                sFlEntryPnts.SetValue(lot, new Vector3[0]);
                for (int i = 0; i < 20; i++)
                {
                    int k = FlPlanOnce(npc, lot, false, ref planErr);
                    if (k == 1) nLocked++; else if (k == 0) ok++; else if (k == 2) other++; else skipped++;
                }
                // The firefighter's own plan (RespondToEmegency.Run): Lot.PlanToLot with planning as a car.
                for (int i = 0; i < 20; i++)
                {
                    int k = FlPlanOnce(npc, lot, true, ref planErr);
                    if (k == 1) carLocked++; else if (k == 0) carOk++; else if (k == 2) carOther++; else skipped++;
                }
            }
            finally
            {
                sFlEntryPnts.SetValue(lot, saved);
                foreach (Door d in locked) if (d != null && !d.HasBeenDestroyed) d.SetLockType(CommonDoor.tLock.Anybody);
            }
            int rp = c[kFjgDoor] + c[kFjgEntrance] - rp0;
            return "goal: " + npc.FullName + " (" + (int)Math.Sqrt(far) + " m away) onto " + lot.Name + " (point inside in room " + room + ", " + locked.Count + " doors locked Nobody over " + nRooms
                + " rooms, front door included, entry points hidden): 20 PlanToLotEx plans: locked goal " + nLocked + ", ok " + ok + ", other " + other
                + "; 20 PlanToLot plans as a car (the firefighter's trip): locked goal " + carLocked + ", ok " + carOk + ", other " + carOther
                + (skipped > 0 ? "; plans not made " + skipped + (planErr != null ? " (" + planErr + ")" : " (no route: the NPC left the world or was reset)") : "")
                + "; hook seen " + (c[kFjgSeen] - seen0) + ", replanned by the hook " + rp + ", hook failed " + (c[kFjgFailed] - failed0)
                + "; goal verdict: " + (locked.Count == 0 ? "NOT-REPRODUCED" : FireLeadsCore.GoalVerdict(nLocked + carLocked, rp));
        }

        // The rooms reachable from room through open portals (stairs, arches: portal objects that are not doors), and the
        // doors of those rooms. Every portal object of the lot is asked for its room connections: the first in-game run found
        // no portal through Lot.GetObjectsInRoom for the room holding the lot's point inside, so membership is read from the
        // portals' own connections instead.
        static List<Door> FlRoomDoors(Lot lot, int room, out List<int> rooms)
        {
            rooms = new List<int>();
            List<Door> doors = new List<Door>();
            if (room == 0) return doors;
            IPortalConnectionObject[] all = lot == null ? null : lot.GetObjects<IPortalConnectionObject>();
            if (all == null) return doors;
            rooms.Add(room);
            for (int k = 0; k < rooms.Count; k++)
            {
                if (rooms[k] == 0) continue;  // an open portal to the outside: listed, not followed
                foreach (IPortalConnectionObject o in all)
                {
                    int[] con = o == null ? null : o.GetRoomConnections();
                    if (con == null || Array.IndexOf(con, rooms[k]) < 0) continue;
                    Door d = o as Door;
                    if (d != null) { if (!doors.Contains(d)) doors.Add(d); continue; }
                    foreach (int r in con) if (!rooms.Contains(r)) rooms.Add(r);
                }
            }
            // Doors also by their two sides, in case a door's portal connections do not name the room.
            Door[] byside = lot.GetObjects<Door>();
            if (byside != null) foreach (Door d in byside)
                if (d != null && !doors.Contains(d) && (rooms.Contains(d.GetRoomIdOfDoorSide(CommonDoor.tSide.Front)) && d.GetRoomIdOfDoorSide(CommonDoor.tSide.Front) != 0
                    || rooms.Contains(d.GetRoomIdOfDoorSide(CommonDoor.tSide.Back)) && d.GetRoomIdOfDoorSide(CommonDoor.tSide.Back) != 0)) doors.Add(d);
            return doors;
        }

        // One probe plan onto lot: 0 ok, 1 locked goal, 2 other failure, -1 not made (the NPC has no route: out of the world or
        // mid-reset, e.g. moved by the place task of the fire probe just before; or the plan threw, first exception in err).
        static int FlPlanOnce(Sim npc, Lot lot, bool asCar, ref string err)
        {
            if (npc == null || npc.HasBeenDestroyed || !npc.InWorld) return -1;
            try
            {
                Route r = npc.CreateRoute();
                if (r == null) return -1;
                if (asCar) r.SetOption(Route.RouteOption.EnablePlanningAsCar, true);
                RoutePlanResult res = asCar ? lot.PlanToLot(r) : lot.PlanToLotEx(r);
                return res.mType == RoutePlanResultType.FailedBecauseDestinationPortalLocked ? 1 : res.Succeeded() ? 0 : 2;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { if (err == null) err = FlExc(e); return -1; }
        }

        // Locks a room as the fire job locks a trap room (FireFightingJob.LockDoorsInRoom: every unlocked door Nobody, front
        // doors included, IAmNotAFrontDoor skipped, through open portals), then the lot's front door, the player's case shape
        // (the hall's front door locked too, goal behind it). Doors it changed are listed for the restore.
        static int FlLockRoom(Lot lot, int room, List<Door> changed)
        {
            List<int> rooms;
            foreach (Door d in FlRoomDoors(lot, room, out rooms))
                if (d != null && !d.IsLocked && !(d is IAmNotAFrontDoor)) { d.SetLockType(CommonDoor.tLock.Nobody); changed.Add(d); }
            Door front = lot.FindFrontDoor();
            if (front != null && !front.IsLocked && !(front is IAmNotAFrontDoor)) { front.SetLockType(CommonDoor.tLock.Nobody); changed.Add(front); }
            return rooms.Contains(0) ? rooms.Count - 1 : rooms.Count;
        }

        static string FlProbeRubble()
        {
            string err;
            Lot lot;
            FireFightingJob job = FlMakeJob(JobId.Earthquake, delegate(FireFightingJob j) { List<Sim> r = sFlRubbleSims == null ? null : sFlRubbleSims.GetValue(j) as List<Sim>; return r != null && r.Count > 0; }, null, out lot, out err);
            if (job == null) return "rubble: " + err + "; rubble verdict: NOT-REPRODUCED";
            for (int i = 0; i < 60; i++) Simulator.Sleep(1);
            FirefighterEmergencySituation s = sFloSituation.GetValue(job) as FirefighterEmergencySituation;
            Sim v = null;
            if (s != null && s.RubblePiles != null)
                foreach (KeyValuePair<GameObject, Sim> kv in s.RubblePiles)
                    if (kv.Value != null && !kv.Value.HasBeenDestroyed && !IsPlayerSim(kv.Value)) { v = kv.Value; break; }
            if (v == null) return "rubble: Earthquake job on " + lot.Name + ": no NPC rubble victim (piles " + (s == null || s.RubblePiles == null ? 0 : s.RubblePiles.Count) + "); rubble verdict: NOT-REPRODUCED";
            int before = FrrCount(s, v), ru0 = PatchCounters()[kFrrReuse];
            v.SetObjectToReset();
            for (int i = 0; i < 90; i++) Simulator.Sleep(1);
            int after = FrrCount(s, v), ru = PatchCounters()[kFrrReuse] - ru0;
            return "rubble: Earthquake job on " + lot.Name + ": reset " + v.FullName + ": piles for it before " + before + ", after " + after + ", reused by the hook " + ru
                + "; rubble verdict: " + FireLeadsCore.RubbleVerdict(after, ru);
        }
    }
}
