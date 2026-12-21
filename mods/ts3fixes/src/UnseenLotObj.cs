using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // unseenlotobj (docs/2005 §2, default off, NPCs only; rules in UnseenLotObjCore.cs).
    //
    // An unseen NPC's own Route.Plan to an object on the lot it stands on (the resort and party buffets'
    // ServingContainerGroup_GrabAServing > Plate: 426 failed plans in 60 soak runs, 415 of them cut by the unseen deadline
    // at 150-220 ms) is cut by phase A and comes back "no path". The unseen fallback's recovery was built for trips: the far
    // tier holds the Sim and moves it to a hand-off point 8-15 m before the goal or to the lot's entry point, the medium tier
    // ghosts there, the plain teleport refuses an object position (not routable). For a goal on the Sim's own lot that moves
    // the Sim away from the object, and the plan from there is cut again; EA's buffet code then plans its slot route and
    // cuts a third time (RunBodyForGrabAServing ignores the line route's result). Each attempt costs 2-3 cut plans of
    // ~200 ms and the NPC never eats.
    //
    // With the switch on, at such a cut (kind 0, the Sim's own task) the NPC is placed on a free routable spot next to the
    // object first: EA's FindGoodLocationNearbyOnLevel (Routable | TemporaryPlacement, the object's level, as EA places a
    // Sim beside its houseboat), within 3 m of the object, in the object's room, reached from the Sim's room by the room walk
    // with his own door rights (HrWalkTo: locks, hidden rooms, one-way doors; an outdoor gate locked to him closes an
    // outdoor-to-outdoor move), never indoors while the lot has a privacy situation. The same route is then planned once more
    // from there, as the unseen teleport does (UfTeleport). Anything else: the fallback's own recovery runs as without
    // the switch.
    //
    // Never: a household or selected Sim (IsPlayerSim first, true on any doubt), a Sim someone may see (UfWhy != 0,
    // TownieUnseen), a pet or a Sim carrying a child, the active household's lot, the camera's lot or a lot in view, a spot
    // in view, a moving houseboat, an apartment shell, a tomb or hidden room, a pool, a spot another Sim stands on, a goal
    // more than 3 m from the object (another errand), a Sim already within 3 m of it. One placement per Sim per 10
    // sim-minutes; a spot search next to an object that found nothing, or a replan from next to it that failed, is not
    // repeated for 60 sim-minutes (24 sim-hours after UnseenLotObjCore.kFailLong failed replans in a row: each failed
    // replan is one more plan cut at the unseen cap with the routing lock held, docs/2005 §2.1).
    //
    // Hook: none of its own. UfPlanBody's cut branch (UnseenFallback.cs) asks UloPlace before UfCutRecover, only when
    // the tuning was on at load (sUloArmed, ApplyUnseenLotObj from ApplyTuned); the switch is read again per cut.
    // Counters 9640-9650 (UnseenLotObjCore.kC*), 21120 would (case seen with the runtime switch off). Check: UnseenLotObjCheck.
    public static partial class Fixes
    {
        const int kUloLogMax = 200, kUloMax = 512;
        static bool sUloArmed;
        static int sUloLogged;
        // SimDescriptionId -> sim tick of the last placement; object id -> sim tick of the last spot search that found nothing
        // or of the last failed replan; object id -> failed replans in a row
        static readonly Dictionary<ulong, long> sUloLast = new Dictionary<ulong, long>(), sUloNoSpot = new Dictionary<ulong, long>();
        static readonly Dictionary<ulong, int> sUloFails = new Dictionary<ulong, int>();
        static readonly long kUloLoopTicks = SimClock.ConvertToTicks(10f, TimeUnit.Minutes), kUloNoSpotTicks = SimClock.ConvertToTicks(60f, TimeUnit.Minutes),
            kUloFailLongTicks = SimClock.ConvertToTicks(24f, TimeUnit.Hours);

        static void ApplyUnseenLotObj()
        {
            // called from ApplyTuned: the package tuning is set there. Default off: nothing is armed.
            if (sUloArmed || !Instantiator.kUnseenLotObj) return;
            World.OnWorldQuitEventHandler += delegate { sUloLast.Clear(); sUloNoSpot.Clear(); sUloFails.Clear(); };
            sUloArmed = true;
            AppliedLog().Add("unseenlotobj: armed in the unseen fallback's cut branch (UfPlanBody)");
        }

        static void UloLog(string s)
        {
            if (sUloLogged >= kUloLogMax) return;
            sUloLogged++;
            DiagLine("unseenlotobj: " + s);
        }

        static bool UloRecent(Dictionary<ulong, long> d, ulong id, long now, long window)
        {
            long last;
            return UnseenLotObjCore.Recent(d.TryGetValue(id, out last), last, now, window);
        }

        // Another live Sim stands within 0.75 m of the spot (unseenskipwalk's UswSimAt rule, docs/893 on the fork; kept here so this
        // fix builds on its own).
        static bool UloSimAt(Vector3 pos, Sim self)
        {
            Sim[] near = Sims3.Gameplay.Queries.GetObjects<Sim>(pos, 0.75f);
            if (near == null) return false;
            for (int i = 0; i < near.Length; i++)
                if (near[i] != null && !ReferenceEquals(near[i], self) && !near[i].HasBeenDestroyed) return true;
            return false;
        }

        static void UloNote(Dictionary<ulong, long> d, ulong id, long now)
        {
            if (d.Count >= kUloMax) d.Clear();
            d[id] = now;
        }

        // the object memo's window: long once the replans from next to the object failed kFailLong times in a row
        static long UloMemoTicks(ulong id)
        {
            int n;
            return UnseenLotObjCore.MemoLong(sUloFails.TryGetValue(id, out n) ? n : 0) ? kUloFailLongTicks : kUloNoSpotTicks;
        }

        // after the replan: a success clears the object's failures; a failure counts one more and memoises the object
        static void UloReplanNote(GameObject t, bool ok, long now)
        {
            ulong id = t.ObjectId.Value;
            int had;
            int n = UnseenLotObjCore.Fails(sUloFails.TryGetValue(id, out had) ? had : 0, ok);
            if (n == 0) { sUloFails.Remove(id); return; }
            if (sUloFails.Count >= kUloMax) sUloFails.Clear();
            sUloFails[id] = n;
            UloNote(sUloNoSpot, id, now);
            if (n == UnseenLotObjCore.kFailLong) UloLog(t.GetType().Name + " 0x" + id.ToString("X") + ": " + n + " replans from next to it failed in a row, kept out of the fix for 24 sim-hours");
        }

        // an outdoor gate (a door with an outside room on both sides) EA does not let this Sim through
        static bool UloOutdoorGateClosed(Lot lot, Sim sim)
        {
            foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
            {
                if (d == null || d.HasBeenDestroyed) continue;
                int[] rc = d.GetRoomConnections();
                if (rc == null || rc.Length < 2 || !LotManager.RoomIdIsOutside(rc[0]) || !LotManager.RoomIdIsOutside(rc[1])) continue;
                bool open;
                try { open = d.IsAllowedThrough(sim); } catch (Exception) { open = false; }  // EA reads mLockOwner without a null check
                if (!open) return true;
            }
            return false;
        }

        // 1 = the Sim may walk from his room to the spot's room on his own door rights, 0 = no, -1 = unknown (a portal threw)
        static int UloReach(Lot lot, Sim sim, int simRoom, int spotRoom)
        {
            bool simOut = LotManager.RoomIdIsOutside(simRoom), spotOut = LotManager.RoomIdIsOutside(spotRoom);
            int how = UnseenLotObjCore.Walk(simOut, spotOut);
            if (how == UnseenLotObjCore.kWalkNone) return UloOutdoorGateClosed(lot, sim) ? 0 : 1;
            int n;
            bool? r;
            if (how == UnseenLotObjCore.kWalkFromSim)
                r = HrWalkTo(lot, simRoom, delegate (int room) { return UnseenLotObjCore.WalkGoal(room, spotRoom, LotManager.RoomIdIsOutside(room), spotOut); },
                    delegate (IPortalConnectionObject p, int from, int to) { return p.IsAllowedThrough(from, to, sim) == PortalRestriction.None; }, out n);
            else  // from the spot's room out, each portal asked for the step the Sim takes (into the room)
                r = HrWalkTo(lot, spotRoom, LotManager.RoomIdIsOutside,
                    delegate (IPortalConnectionObject p, int from, int to) { return p.IsAllowedThrough(to, from, sim) == PortalRestriction.None; }, out n);
            return r.HasValue ? (r.Value ? 1 : 0) : -1;
        }

        public partial class RouteBackoffHook
        {
            // At a cut own-task Route.Plan of an unseen Sim (UfPlanBody's cut branch): true = placed next to the target
            // object and r is the plan from there. No catch round the replan: a reset must unwind the Sim's stack.
            bool UloPlace(Sim sim, Vector3 dest, out RoutePlanResult r)
            {
                r = default(RoutePlanResult);
                if (!sUloArmed || sim == null || IsPlayerSim(sim)) return false;  // household rule first (true on any doubt)
                int[] c = PatchCounters();
                const int s0 = UnseenLotObjCore.kSlot;
                Vector3 pos = Vector3.Invalid, fwd = Vector3.Invalid;
                long now = SimClock.CurrentTicks;
                GameObject t;
                Lot lot;
                InteractionInstance ii;
                try
                {
                    UnseenLotObjCore.Case k = new UnseenLotObjCore.Case();
                    k.Cut = true;
                    k.Npc = true;
                    k.OwnTask = Simulator.CurrentTask == sim.ObjectId;
                    ii = sim.CurrentInteraction;
                    t = ii != null ? ii.Target as GameObject : null;
                    k.Object = t != null && !(t is Sim) && !(t is Terrain) && !(t is Lot) && !t.HasBeenDestroyed && t.InWorld;
                    if (UnseenLotObjCore.Decide(k) == UnseenLotObjCore.kNone) return false;
                    SimDescription sd = sim.SimDescription;
                    if (sd == null) return false;
                    lot = sim.LotCurrent;
                    bool goalValid = dest != Vector3.Origin && dest != Vector3.Invalid;
                    k.Why = UfWhy(sim);
                    k.Standing = k.Why == UnseenLotObjCore.kWhyUnseen && TownieUnseen(sim, null);
                    k.Plain = sd.IsHuman && sd.ChildOrAbove && sim.CarryingChildPosture == null;
                    k.SameLot = lot != null && !lot.IsWorldLot && t.LotCurrent == lot && goalValid && LotManager.GetLotAtPoint(dest) == lot;
                    k.LotKind = k.SameLot && lot != Household.ActiveHouseholdLot && HouseboatOk(lot) && (lot.BuildableShells == null || lot.BuildableShells.Length == 0);
                    k.LotUnseen = k.LotKind && !UfLotSeen(lot);
                    k.GoalNear = goalValid && (dest - t.Position).Length() <= UnseenLotObjCore.kGoalNearM;
                    k.FarEnough = goalValid && (dest - sim.Position).Length() >= UnseenLotObjCore.kMinMoveM;
                    k.Loop = UloRecent(sUloLast, sd.SimDescriptionId, now, kUloLoopTicks);
                    k.Memo = UloRecent(sUloNoSpot, t.ObjectId.Value, now, UloMemoTicks(t.ObjectId.Value));
                    int d = UnseenLotObjCore.Decide(k);
                    c[s0 + UnseenLotObjCore.kCCases]++;
                    if (d != UnseenLotObjCore.kGo) { c[s0 + UnseenLotObjCore.DecideCounter(d)]++; return false; }
                    // Runtime switch off (hook armed at load): the case is counted after the read-only Decide and EA's
                    // fallback runs; the spot search (FindGoodLocation, door walk) is skipped off, it costs and only the on path needs it.
                    if (!ShortcutOn("unseenlotobj")) { c[kUloWould]++; return false; }

                    UnseenLotObjCore.SpotCase s = new UnseenLotObjCore.SpotCase();
                    pos = t.Position;
                    fwd = sim.ForwardVector;
                    s.Found = GlobalFunctions.FindGoodLocationNearbyOnLevel(sim, t.Level, ref pos, ref fwd, FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.TemporaryPlacement);
                    if (!s.Found) UloNote(sUloNoSpot, t.ObjectId.Value, now);
                    else
                    {
                        int spotRoom = World.GetRoomId(pos), objRoom = t.RoomId;
                        bool spotOut = LotManager.RoomIdIsOutside(spotRoom);
                        s.OnLot = LotManager.GetLotAtPoint(pos) == lot;
                        s.Near = (pos - t.Position).Length() <= UnseenLotObjCore.kSpotNearM;
                        s.SameRoom = spotRoom == objRoom || (spotOut && LotManager.RoomIdIsOutside(objRoom));
                        s.Hidden = TombRoomManager.IsPointInATombOrHiddenRoom(pos) || lot.IsRoomHidden(spotRoom);
                        s.Water = spotOut && BelowGroundOutdoors(pos);
                        s.SimThere = UloSimAt(pos, sim);
                        s.Private = !spotOut && lot.HasPrivacySituation;
                        s.Reach = s.OnLot && s.SameRoom && !s.Hidden ? UloReach(lot, sim, sim.RoomId, spotRoom) : 0;
                        s.Unseen = UfGoalUnseen(pos);
                        s.StillCase = !sim.HasBeenDestroyed && !IsPlayerSim(sim) && ReferenceEquals(sim.CurrentInteraction, ii)
                            && UfWhy(sim) == UnseenLotObjCore.kWhyUnseen && TownieUnseen(sim, null) && !UfLotSeen(lot) && IsPointRoutable(pos);
                    }
                    int sp = UnseenLotObjCore.Spot(s);
                    if (sp != UnseenLotObjCore.kSpotOk) { c[s0 + UnseenLotObjCore.SpotCounter(sp)]++; return false; }
                    UloNote(sUloLast, sd.SimDescriptionId, now);
                }
                catch (ResetException) { throw; }
                catch (Exception e)
                {
                    c[s0 + UnseenLotObjCore.kCErrors]++;
                    UloLog("error " + e.GetType().Name + ": " + e.Message);
                    return false;
                }

                Vector3 from = sim.Position;
                PlaceSim(sim, pos, fwd, "unseenlotobj " + t.GetType().Name);
                UfTpNote(sim, pos);  // the unseen teleport's placement list: the load cleanup knows this spot as ours
                c[s0 + UnseenLotObjCore.kCPlaced]++;
                try
                {
                    UloLog(sim.FullName + " npc, " + ii.GetType().Name + " on " + t.GetType().Name + " at " + lot.Name + ", cut plan, placed "
                        + (pos - from).Length().ToString("0.0") + " m on, " + (pos - t.Position).Length().ToString("0.0") + " m from the object");
                }
                catch (ResetException) { throw; }
                catch (Exception) { }
                bool marked = UfSend(1);
                try { r = PlanBackoff(marked); }
                finally { if (marked) UfSend(2); }
                bool ok = r.mType == RoutePlanResultType.Succeeded;
                c[s0 + (ok ? UnseenLotObjCore.kCReplanOk : UnseenLotObjCore.kCReplanFail)]++;
                UloReplanNote(t, ok, now);
                UfGuardNote(sim.ObjectId.Value, "unseenlotobj, next plan " + r.mType);
                return true;
            }
        }

        // Harness check (agent "check unseenlotobj"): the rules as the game build sees them.
        // "result": one line "unseenlotobj result (switch on|off): would 21120=, fixed 9641=, errors <slot>=, cases 9640=, replan ok 9642=,
        // replan failed 9643=" (also to ts3native.log).
        const int kUloWould = 21120;  // block 21120-21159 (fixes-21120): a case seen with the runtime switch off (EA's fallback kept)
        public static object UnseenLotObjCheck(string what)
        {
            if (what == "result")
            {
                int[] rc = PatchCounters();
                const int r0 = UnseenLotObjCore.kSlot;
                string line = "unseenlotobj result (switch " + (ShortcutOn("unseenlotobj") ? "on" : "off") + "): would 21120=" + rc[kUloWould]
                    + ", fixed " + (r0 + UnseenLotObjCore.kCPlaced) + "=" + rc[r0 + UnseenLotObjCore.kCPlaced]
                    + ", errors " + (r0 + UnseenLotObjCore.kCErrors) + "=" + rc[r0 + UnseenLotObjCore.kCErrors]
                    + ", cases " + r0 + "=" + rc[r0] + ", replan ok " + (r0 + 2) + "=" + rc[r0 + 2] + ", replan failed " + (r0 + 3) + "=" + rc[r0 + 3];
                DiagLine(line);
                return line;
            }
            UnseenLotObjCore.Case k = new UnseenLotObjCore.Case();
            k.Cut = k.OwnTask = k.Npc = k.Object = k.Standing = k.Plain = k.SameLot = k.LotKind = k.LotUnseen = k.GoalNear = k.FarEnough = true;
            bool go = UnseenLotObjCore.Decide(k) == UnseenLotObjCore.kGo;
            k.Npc = false;
            bool ctlHousehold = UnseenLotObjCore.Decide(k) == UnseenLotObjCore.kNone;
            k.Npc = true; k.Why = UnseenFallbackCore.kNearViewers;
            bool ctlSeen = UnseenLotObjCore.Decide(k) == UnseenLotObjCore.kSeen;
            k.Why = 0; k.LotKind = false;
            bool ctlLot = UnseenLotObjCore.Decide(k) == UnseenLotObjCore.kLot;
            UnseenLotObjCore.SpotCase s = new UnseenLotObjCore.SpotCase();
            s.Found = s.OnLot = s.Near = s.SameRoom = s.Unseen = s.StillCase = true; s.Reach = 1;
            bool spot = UnseenLotObjCore.Spot(s) == UnseenLotObjCore.kSpotOk;
            s.Reach = 0;
            bool ctlLocked = UnseenLotObjCore.Spot(s) == UnseenLotObjCore.kSpotClosed;
            s.Reach = 1; s.Private = true;
            bool ctlPrivate = UnseenLotObjCore.Spot(s) == UnseenLotObjCore.kSpotClosed;
            bool ok = go && ctlHousehold && ctlSeen && ctlLot && spot && ctlLocked && ctlPrivate;
            int[] c = PatchCounters();
            const int s0 = UnseenLotObjCore.kSlot;
            return (ok ? "OK" : "FAIL") + " unseenlotobj: go " + go + ", household " + ctlHousehold + ", seen " + ctlSeen + ", lot " + ctlLot
                + ", spot " + spot + ", locked " + ctlLocked + ", private " + ctlPrivate + "; armed " + sUloArmed + ", switch " + ShortcutOn("unseenlotobj")
                + ", cases " + c[s0] + ", placed " + c[s0 + 1] + ", replan ok " + c[s0 + 2] + " / failed " + c[s0 + 3];
        }
    }
}
