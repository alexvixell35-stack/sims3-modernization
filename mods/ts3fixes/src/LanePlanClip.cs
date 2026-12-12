using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // laneplanclip / laneplancliphh (docs/704, 2026-12-11, default off, built from code, NOT RUN). Player log 2026-12-11
    // (v0.3.4, France, issue 1): an NPC on the phone (Phone.Call's chat loop waits on WaitForExitReason, no LoopIdle) stood on
    // a door's lane end; every other Sim's plan through that door failed FailedBecauseDestinationPortalLocked (18) with no lock
    // ("locked 0", no privacy), the household's Go Here and Visit orders included, until the player moved him.
    // [verified, decompiled] RoutingComponent.PushSimsStatic gives BePushed to a Sim in an interaction only when that
    // interaction is IBePushedCanCancel (Phone.Call is not) or the caller forces it, and EA pushes lane holders only from
    // Door.DoAdditionalLaneChecks after a plan that SUCCEEDED. [verified bytes, docs/686 §7a, docs/895 §2a/§2b] the 18 is the
    // native lane-end cell test reading the holder's footprint; that test skips the route's ignored objects, and a Sim
    // footprint (class 1) is never cached, so no probe plan is needed before the replan.
    // Trigger: a plan that failed 18 reaches the game's DoRoute (BuRouteHook.RouteBlocked, the one DoRoute hook: on the
    // walker's own task, where the walk is), no door refuses the walker (CommonDoor.IsAllowedThrough, LockedDoorsDuringPlan:
    // EA's own lock test, ClipEngine.CcPortalLock), no privacy situation of the goal's room holds for it (StandWaitLocked's
    // rule, same call; a bathroom in use elsewhere is left to the replan, which still asks EA's handler: docs/704 §7), the
    // walk is not to a holder itself (a social's partner waiting in the doorway: the walk would end on it), and
    // a standing Sim is within the door's 0.5 m of a lane end of a door of the walker's room or the goal's room (then the
    // other doors of those lots).
    // Action: the same route planned again with only those Sims ignored (Route.AddObjectToIgnoreForRoute, at most 3): the
    // walker walks through them at the door (a portal: no grace). Walls, objects, other Sims, locks and privacy still count;
    // the route's own destinations are kept (a player's order is not redirected, only its way changes); a plan that ends on a
    // Sim or in a crib is not walked. After the walk the ignores are removed; a Sim standing where it ended (a holder that
    // moved there meanwhile) is stepped off with laneidlenudge's short room-only walk (LinPlan). Nothing else changes.
    // Household and selected walkers need laneplancliphh (acts only with laneplanclip). Off at load: nothing runs (one
    // static test in the DoRoute hook). On at load and set off later: compare mode, "would clip" counted, nothing done.
    // Counters 9380-9392 (docs/registry.md). Check: LanePlanClipCheck.
    public static partial class Fixes
    {
        const int kLpcCases = 9380, kLpcClipped = 9381, kLpcWould = 9382, kLpcLocked = 9383, kLpcExempt = 9384, kLpcNoPlan = 9385,
            kLpcEndRefused = 9386, kLpcCooling = 9387, kLpcStopped = 9388, kLpcStepOff = 9389, kLpcHousehold = 9390, kLpcOrders = 9391,
            kLpcErrors = 9392;  // 9393-9396 laneidlenudge's inventory-target push (LaneIdle.cs), 9397-9399 spare

        sealed class LpcCase
        {
            public readonly List<ObjectGuid> Ignored = new List<ObjectGuid>();
            public readonly List<Vector3> HolderAt = new List<Vector3>();
            public string Head = "";
            public Vector3 End;
        }

        static bool sLpcOn;  // read once at load (ApplyLanePlanClip): the rule runs only when the switch was on then
        static readonly Dictionary<ulong, float> sLpcFailAt = new Dictionary<ulong, float>();  // walker -> sim-min of its last failed clip plan
        static readonly List<GameObject> sLpcDoors = new List<GameObject>();
        static readonly List<Sim> sLpcHolders = new List<Sim>();
        static readonly LineCapCore sLpcCap = new LineCapCore(20, 60000, 300);
        static string sLpcLast = "", sLpcLastError = "";

        static void ApplyLanePlanClip()
        {
            sLpcOn = ShortcutOn("laneplanclip");
            sLpcFailAt.Clear();
        }

        static void LpcLine(string text)
        {
            sLpcLast = text;
            if (sLpcCap.Take(System.Environment.TickCount)) DiagLine("laneplanclip: " + text);
        }

        static void LpcError(int site, Exception e)
        {
            int[] c = PatchCounters();
            if (c[kLpcErrors]++ < 3) DiagLine("laneplanclip: error at " + (site == 0 ? "begin" : "after") + ": " + e.GetType().Name + ": " + e.Message);
            sLpcLastError = e.GetType().Name + ": " + e.Message;
        }

        static void LpcAddDoor(GameObject d)
        {
            if (d == null || d.HasBeenDestroyed || d.PortalComponent == null || sLpcDoors.Count >= LanePlanClipCore.kMaxDoors || sLpcDoors.Contains(d)) return;
            sLpcDoors.Add(d);
        }

        // The doors to read: the walker's room's and the goal room's (CcPortalLock collects them and reads EA's locks), then the
        // other doors of those lots. doorLock / privacy: CcPortalLock's answer split by its reason. privacyRoom: the room of
        // lot whose privacy situations count (LanePlanClipCore.PrivacyRoom: the goal's room).
        static void LpcDoors(Sim sim, RoutePlanResult pr, Lot lot, int room, int privacyRoom, ref bool doorLock, ref bool privacy, ref string why)
        {
            if (lot == null || lot.IsWorldLot || room < 0) return;
            List<GameObject> ds;
            string w;
            if (CcPortalLock(sim, pr, lot, room, privacyRoom, out ds, out w) == TendClipCore.kLocked)
            {
                if (w.StartsWith("privacy", StringComparison.Ordinal)) privacy = true; else doorLock = true;
                if (why.Length == 0) why = w;
            }
            foreach (GameObject d in ds) LpcAddDoor(d);
        }

        // The Sims standing on the lane ends of sLpcDoors (LanePlanClipCore.Holder); a holder's door that refuses the walker
        // counts as a lock (the planner would refuse it too: clipping past its holder opens nothing).
        static string LpcHolders(Sim sim, ref bool doorLock)
        {
            string doorName = "";
            foreach (GameObject door in sLpcDoors)
            {
                PortalComponent pc = door.PortalComponent;
                uint lanes = pc.GetNumLanes();
                int before = sLpcHolders.Count;
                for (uint i = 0; i < lanes && i < 4; i++)
                {
                    Slot[] ss = pc.GetSlotsForLaneIndex(i);
                    if (ss == null || ss.Length == 0) continue;
                    for (int e = 0; e < 2; e++)
                    {
                        Vector3 end = door.GetPositionOfSlot(ss[e == 0 ? 0 : ss.Length - 1]);
                        foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(end, LanePlanClipCore.kLaneRadius))
                        {
                            if (s == null || s.HasBeenDestroyed || s.SimDescription == null || sLpcHolders.Contains(s) || Math.Abs(s.Position.y - end.y) > 1f) continue;
                            if (LanePlanClipCore.Holder(s == sim, s != sim && SwnWalking(s), sLpcHolders.Count)) sLpcHolders.Add(s);
                        }
                    }
                }
                if (sLpcHolders.Count == before) continue;
                CommonDoor cd = door as CommonDoor;
                if (cd != null && !cd.IsAllowedThrough(sim)) doorLock = true;
                if (doorName.Length == 0) doorName = door.GetType().Name + " 0x" + door.ObjectId.Value.ToString("X") + " at " + V(door.Position);
            }
            return doorName;
        }

        // BuRouteHook.RouteLanePlan, a failed plan in DoRoute (switch on at load). Null = not this rule's (the next rule runs,
        // r as it was). Else r is planned with the holders ignored and the caller walks it, then CcUnignore.
        static LpcCase LpcBegin(Sim sim, Route r)
        {
            if (sim == null || r == null || sim.HasBeenDestroyed || sim.SimDescription == null) return null;
            RoutePlanResult saved = r.PlanResult;
            if ((int)saved.mType != LanePlanClipCore.kPortalLocked || sim.HasExitReason()) return null;
            int[] c = PatchCounters();
            sLpcDoors.Clear();
            sLpcHolders.Clear();
            bool doorLock = false, privacy = false;
            string why = "";
            Lot simLot = sim.LotCurrent, goalLot = null;
            int goalRoom = -1;
            Vector3 goal = r.GetApproximateOriginalDestination();
            if (BuValid(goal))
            {
                LotLocation gl = LotLocation.Invalid;
                goalLot = LotManager.GetLot(World.GetLotLocation(goal, ref gl));
                if (gl != LotLocation.Invalid) goalRoom = gl.mRoom;
            }
            // docs/704 §7: only the goal room's privacy counts up front (EA's handler locks a portal into its owner's room only)
            bool goalKnown = goalLot != null && goalRoom >= 0;
            LpcDoors(sim, saved, simLot, sim.RoomId, LanePlanClipCore.PrivacyRoom(goalKnown, simLot == goalLot, goalRoom), ref doorLock, ref privacy, ref why);
            if (goalLot != simLot || goalRoom != sim.RoomId)
                LpcDoors(sim, saved, goalLot, goalRoom, LanePlanClipCore.PrivacyRoom(goalKnown, true, goalRoom), ref doorLock, ref privacy, ref why);
            for (int k = 0; k < 2; k++)
            {
                Lot lot = k == 0 ? simLot : goalLot;
                if (lot == null || lot.IsWorldLot || (k == 1 && lot == simLot)) continue;
                foreach (CommonDoor d in lot.GetObjects<CommonDoor>()) LpcAddDoor(d);
            }
            string door = LpcHolders(sim, ref doorLock);
            if (doorLock && why.Length == 0) why = "the holder's door refuses it";
            float now = SimClock.ElapsedTime(TimeUnit.Minutes), failAt;
            bool player = IsPlayerSim(sim), on = ShortcutOn("laneplanclip");
            int step = LanePlanClipCore.Decide((int)saved.mType, sLpcHolders.Count, doorLock, privacy, sim.SimDescription.IsHuman, player, on,
                ShortcutOn("laneplancliphh"), sLpcFailAt.TryGetValue(sim.ObjectId.Value, out failAt) ? now - failAt : -1f);
            InteractionInstance ia = sim.InteractionQueue != null ? (sim.InteractionQueue.GetCurrentInteraction() ?? sim.InteractionQueue.TransitionInteraction) : null;
            Sim target = ia != null ? ia.Target as Sim : null;
            step = LanePlanClipCore.ToHolder(step, target != null && sLpcHolders.Contains(target));
            if (step == LanePlanClipCore.kNotCase) return null;
            c[kLpcCases]++;
            string holders = "";
            foreach (Sim h in sLpcHolders) holders += (holders.Length > 0 ? "; " : "") + h.FullName + " (" + ShlWho(h) + ", " + SwfIa(h) + " at " + V(h.Position) + ")";
            bool order = SwnPlayerOrder(sim);
            string head = sim.FullName + " (" + ShlWho(sim) + (order ? ", player's order" : "") + ", " + SwfIa(sim) + ") at " + V(sim.Position) + ", goal " + V(goal)
                + ", door " + door + ", holders " + holders;
            if (step != LanePlanClipCore.kGo)
            {
                c[step == LanePlanClipCore.kWould ? kLpcWould : step == LanePlanClipCore.kExempt ? kLpcExempt : step == LanePlanClipCore.kCooling ? kLpcCooling
                    : step == LanePlanClipCore.kToHolder ? kLpcEndRefused : kLpcLocked]++;
                if (step != LanePlanClipCore.kCooling) LpcLine((step == LanePlanClipCore.kWould ? "off: would clip: " : "kept (" + LanePlanClipCore.kNames[step] + (why.Length > 0 ? ": " + why : "") + "): ") + head);
                return null;
            }
            LpcCase kc = new LpcCase();
            kc.Head = head;
            try
            {
                foreach (Sim h in sLpcHolders)
                {
                    kc.Ignored.Add(h.ObjectId);
                    kc.HolderAt.Add(h.Position);
                    r.AddObjectToIgnoreForRoute(h.ObjectId);
                }
                RoutePlanResult pr = r.Plan();  // the route's own destinations: a player's order keeps its goal, only the way changes
                bool planned = pr.Succeeded();
                Lot endLot = planned ? (LotManager.GetLotAtPoint(pr.mDestination) ?? simLot) : null;
                bool onSim = planned && BuSimAt(pr.mDestination, sim, endLot), crib = planned && CcCrib(endLot, pr.mDestination);
                if (!LanePlanClipCore.EndOk(planned, onSim, crib))
                {
                    CcUnignore(r, kc.Ignored);
                    r.PlanResult = saved;
                    if (sLpcFailAt.Count >= 256) sLpcFailAt.Clear();
                    sLpcFailAt[sim.ObjectId.Value] = now;
                    c[planned ? kLpcEndRefused : kLpcNoPlan]++;
                    LpcLine("kept (" + (planned ? "the walk would end " + (onSim ? "on a Sim" : "in a crib") + " at " + V(pr.mDestination) : "no plan with the holders ignored: " + pr.mType) + "): " + head);
                    return null;
                }
                kc.End = pr.mDestination;
            }
            catch (ResetException) { throw; }
            catch (Exception)
            {
                CcUnignore(r, kc.Ignored);
                r.PlanResult = saved;
                throw;
            }
            c[kLpcClipped]++;
            if (player) c[kLpcHousehold]++;
            if (order) c[kLpcOrders]++;
            LpcLine("clip walk past " + kc.Ignored.Count + " holder(s) to " + V(kc.End) + (order ? " (the player's goal kept)" : "") + ": " + head);
            return kc;
        }

        // After the walk (the ignores are already removed). Returns a short step off a Sim standing where the walk ended, or null.
        static Route LpcAfter(Sim sim, LpcCase k, bool walked)
        {
            int[] c = PatchCounters();
            Vector3 at = sim.Position;
            Lot lot = sim.LotCurrent;
            bool onSim = walked && !sim.HasBeenDestroyed && BuSimAt(at, sim, lot);
            int after = LanePlanClipCore.After(walked, onSim);
            if (after == LanePlanClipCore.kStopped) { c[kLpcStopped]++; LpcLine("walk stopped at " + V(at) + ": " + k.Head); return null; }
            if (after == LanePlanClipCore.kArrived) { LpcLine("arrived at " + V(at) + ": " + k.Head); return null; }
            Vector3 from = k.HolderAt.Count > 0 ? k.HolderAt[0] : at;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(at, LanePlanClipCore.kLaneRadius))
                if (s != null && s != sim && !s.HasBeenDestroyed) { from = s.Position; break; }
            Vector3 spot;
            int plans;
            Route off = LinPlan(sim, lot, sim.RoomId, at, from, SwnPlayerOrder(sim), out spot, out plans);
            c[kLpcStepOff]++;
            LpcLine((off != null ? "ended on a Sim, stepping off to " + V(spot) : "ended on a Sim, no free spot near (" + plans + " plans)") + ": " + k.Head);
            return off;
        }

        // ---- TEST-ONLY aids (docs/704 §6, §8): the probe that showed a standing holder never closes the door to a fresh plan; no repro uses them now ----

        static ulong sLpcStHolder, sLpcStWaiter;
        static Vector3 sLpcStEnd = Vector3.Invalid, sLpcStGoal = Vector3.Invalid;

        static Sim LpcSim(ulong id) { return id == 0 ? null : GameObject.GetObject(new ObjectGuid(id)) as Sim; }

        static Sim LpcFind(string name)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.FullName == name) return s;
            return null;
        }

        static Vector3 LpcOut(Route probe, Vector3 from, Vector3 dir)
        {
            float[] d = { 2f, 1.5f, 1f };
            for (int i = 0; i < d.Length; i++)
            {
                Vector3 p = new Vector3(from.x + dir.x * d[i], from.y, from.z + dir.z * d[i]);
                if (probe.IsPointRoutable(p)) return p;
            }
            return Vector3.Invalid;
        }

        // The repro's door: on the active household's home lot, the inner door nearest the waiter with a lane whose ends lie in
        // two indoor rooms on a floor and room on both sides; the waiter's spot up to 2 m before the near end, the goal up to 2 m past the far end.
        static string LpcStageDoor(Sim w, Route probe, out GameObject best, out Vector3 near, out Vector3 far, out Vector3 wAt, out Vector3 goal)
        {
            best = null;
            near = far = wAt = goal = Vector3.Invalid;
            Lot lot = HhHomeLot();
            if (lot == null) return "stage: home lot not found";
            float bestD = float.MaxValue;
            foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
            {
                Vector3 n, f;
                if (d == null || d.HasBeenDestroyed || d.LockType != CommonDoor.tLock.Anybody || !SwnLaneOf(d, w.Position, out n, out f)) continue;
                LotLocation ln = LotLocation.Invalid, lf = LotLocation.Invalid;
                World.GetLotLocation(n, ref ln);
                World.GetLotLocation(f, ref lf);
                if (ln == LotLocation.Invalid || lf == LotLocation.Invalid || ln.mRoom == lf.mRoom) continue;
                // an inner door only: both lane ends indoors (room 0 is outdoors) on a floor. laneplanclip1211 e/f and
                // laneholderpush1211 b/c (2026-12-12): the front door on the waiter's own tile was the nearest, its far end
                // outside ("the lane end reads terrain LotTerrain"), so EA's MopPuddle (floor tiles only) was refused there.
                if (ln.mRoom == 0 || lf.mRoom == 0 || World.GetTerrainType(n) != TerrainType.LotFloor || World.GetTerrainType(f) != TerrainType.LotFloor) continue;
                Vector3 ax = f - n;
                ax.y = 0f;
                if (ax.Length() < 0.1f) continue;
                ax.Normalize();
                Vector3 a = LpcOut(probe, n, -ax), g = LpcOut(probe, f, ax);
                float dist = (d.Position - w.Position).Length();
                if (a == Vector3.Invalid || g == Vector3.Invalid || dist >= bestD) continue;
                bestD = dist; best = d; near = n; far = f; wAt = a; goal = g;
            }
            return best == null ? "stage: no inner door with a lane between two indoor rooms on a floor and room on both sides" : null;
        }

        // stage:<Waiter Full Name>: the repro's door (LpcStageDoor); an instantiated adult NPC (not of the active household)
        // within 0.4 m of a lane end where EA lets a caller stay (the retired phone repro, docs/704 §8).
        static string LpcStage(string waiterName)
        {
            Sim w = LpcFind(waiterName);
            if (w == null) return "stage: waiter not found";
            Route probe = w.CreateRoute();
            GameObject best;
            Vector3 near, far, wAt, goal;
            string no = LpcStageDoor(w, probe, out best, out near, out far, out wAt, out goal);
            if (no != null) return no;
            Sim npc = null;
            float npcD = float.MaxValue;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || !s.SimDescription.IsHuman || !s.SimDescription.YoungAdultOrAbove
                    || s.IsInActiveHousehold || s.IsSelectable || s == w || s.InteractionQueue == null) continue;
                float dd = (s.Position - far).Length();
                if (dd < npcD) { npcD = dd; npc = s; }
            }
            if (npc == null) return "stage: no instantiated adult NPC";
            npc.InteractionQueue.CancelAllInteractions();
            w.InteractionQueue.CancelAllInteractions();
            w.SetPosition(wAt);
            sLpcStFrom = npc.Position;
            // laneplanclip1211 VOID (2026-12-11): on the lane end itself EA's Call.MoveToSafePositionBeforeCall (a cell phone's
            // ShouldSimMoveBeforeUsing) and DoChat's loop walk the caller off at once, because Call.CanStayInCurrentLocation
            // (Route.IsOkToIdleAtCurrentLocation, 0.5 m) says no. The holder is set on the first spot within the door's 0.4 m
            // of a lane end (the far end first, then the near end) where EA's own test lets a caller stay, as in the player's
            // log (a caller EA left standing there); none: staged false (the repro is HOLLOW).
            Vector3 end = Vector3.Invalid, at = Vector3.Invalid;
            float[] radii = { 0f, 0.15f, 0.25f, 0.35f, 0.4f };
            for (int k = 0; k < 2 && at == Vector3.Invalid; k++)
            {
                Vector3 e = k == 0 ? far : near;
                for (int ri = 0; ri < radii.Length && at == Vector3.Invalid; ri++)
                    for (int dir = 0; dir < (radii[ri] > 0f ? 8 : 1); dir++)
                    {
                        double a = dir * Math.PI / 4.0;
                        Vector3 p = new Vector3(e.x + (float)Math.Cos(a) * radii[ri], e.y, e.z + (float)Math.Sin(a) * radii[ri]);
                        if (!probe.IsPointRoutable(p) || LinNear(p, wAt) < 1f) continue;
                        npc.SetPosition(p);
                        if (!Phone.Call.CanStayInCurrentLocation(npc)) continue;
                        end = e; at = p;
                        break;
                    }
            }
            sLpcStHolder = npc.ObjectId.Value;
            sLpcStWaiter = w.ObjectId.Value;
            sLpcStEnd = end;
            sLpcStSpot = at;
            sLpcStGoal = goal;
            if (at == Vector3.Invalid)
            {
                npc.SetPosition(far);
                return "staged false: no spot within 0.4 m of a lane end of " + best.GetType().Name + " where EA lets a caller stay (Call.CanStayInCurrentLocation)";
            }
            npc.SetForward((end == far ? near : far) - end);
            return "staged true: holder " + npc.FullName + " at " + V(at) + ", " + LinNear(at, end).ToString("0.00") + " m from the " + (end == far ? "far" : "near") + " lane end "
                + V(end) + " of " + best.GetType().Name + " 0x" + best.ObjectId.Value.ToString("X") + ", waiter " + w.FullName + " at " + V(wAt) + ", goal " + V(goal);
        }

        // mop:<Waiter Full Name>:<Holder Full Name>: the repro's door (LpcStageDoor), the holder set on the far lane end and
        // EA's Terrain.MopPuddle ordered on puddles (PuddleManager.AddPuddle) on the far room's tiles beside the lane end.
        // laneplanclip1211 VOID c (2026-12-11): no spot within 0.4 m of the lane end passed Call.CanStayInCurrentLocation
        // (native IsOkToIdleAtCurrentLocation), so a caller there is walked off at once. A mopper is the soaks' holder
        // (combo1211g, docs/704 §7). [verified, decompiled Terrain.Mopping] MopTile routes to RadialRangeDestination(puddle,
        // min 1 m, no max), so a mopper already 1 m or more from the puddle stays; CanMopPuddle(ignoreSims: false) wants no
        // Sim within 0.6 m of the tile centre; each tile is DoTimedLoop(PuddleManager.TimeToMopPuddle = 5 sim-min) in
        // place, then the closest next puddle. So only tiles 0.9-1.3 m from the lane end and beside it (not ahead, where the
        // goal lies) get a puddle: the mopper mops them all without a step. The waiter's goal is past the door, not the
        // puddle or the mopper (mopjam's ToHolder keeps walks to a holder). None of the tiles takes a puddle: staged false.
        // mopauto: the same stage with MopPuddle as the holder's own autonomous pick (Autonomous priority, docs/705
        // laneholderpush-force (retired 2026-12-12, docs/705 §1): the holder must not be on a player's order, and the waiter's push must not outrank it).
        static string LpcStageMop(string names, bool auto)
        {
            int c = names.IndexOf(':');
            Sim w = c > 0 ? LpcFind(names.Substring(0, c)) : null, h = c > 0 ? LpcFind(names.Substring(c + 1)) : null;
            if (w == null || h == null || h == w) return "mop: waiter or holder not found";
            Route probe = w.CreateRoute();
            GameObject best;
            Vector3 near, far, wAt, goal;
            string no = LpcStageDoor(w, probe, out best, out near, out far, out wAt, out goal);
            if (no != null) return no;
            LotLocation lf = LotLocation.Invalid;
            ulong lotId = World.GetLotLocation(far, ref lf);
            Vector3 ax = far - near;
            ax.y = 0f;
            ax.Normalize();
            Vector3 side = new Vector3(-ax.z, 0f, ax.x);
            h.InteractionQueue.CancelAllInteractions();
            w.InteractionQueue.CancelAllInteractions();
            w.SetPosition(wAt);
            // laneplanclip1211 g / laneholderpush1211 d (2026-12-12): Ana mopping on the far slot end did not close the door:
            // Ben's Go Here planned and walked through (off: would clip 0). Per docs/686 §7a a Sim footprint is passable to the
            // lane-end cell test unless the route blocks on people, so which spot closes the door is read here in game, not
            // assumed: the holder is set on each candidate (the far and near slot ends, the threshold midpoint, the door's own
            // position, 0.25 m past each end) and the waiter's own route to the goal is planned (PlanToPoint, no walk); the
            // first spot whose plan answers FailedBecauseDestinationPortalLocked (18) is the stage spot. Each spot's answer
            // (plain and with BlockedByPeople) is named; none gives 18: staged false (HOLLOW) with that table.
            Vector3 mid = (near + far) * 0.5f, dp = best.Position;
            dp.y = far.y;
            Vector3[] spots = { far, near, mid, dp, far + ax * 0.25f, near - ax * 0.25f };
            string[] spotNames = { "far end", "near end", "threshold", "door position", "far end +0.25", "near end -0.25" };
            Vector3 spot = Vector3.Invalid;
            string table = "";
            for (int k = 0; k < spots.Length; k++)
            {
                h.SetPosition(spots[k]);
                int plain = LpcProbePlan(w, goal, false), people = LpcProbePlan(w, goal, true);
                table += " " + spotNames[k] + " " + V(spots[k]) + ": " + plain + "/" + people + ";";
                if (spot == Vector3.Invalid && plain == LanePlanClipCore.kPortalLocked) { spot = spots[k]; sLpcStSpotName = spotNames[k]; }
            }
            if (spot == Vector3.Invalid)
            {
                h.SetPosition(far);
                sLpcStHolder = h.ObjectId.Value; sLpcStWaiter = w.ObjectId.Value; sLpcStEnd = far; sLpcStSpot = far; sLpcStGoal = goal;
                return "staged false: no holder spot closes " + best.GetType().Name + " 0x" + best.ObjectId.Value.ToString("X") + " to the waiter's plan (result plain/BlockedByPeople, 18 = portal locked):" + table;
            }
            h.SetPosition(spot);
            far = spot;
            LotLocation ls = LotLocation.Invalid;
            World.GetLotLocation(spot, ref ls);
            if (ls != LotLocation.Invalid && ls.mRoom != 0) lf = ls;
            List<Vector3> wet = new List<Vector3>();
            string why = "";
            float[] dists = { 1f, 1.2f, 0.9f, 1.4f }, back = { 0f, -0.3f, 0.3f };
            for (int sgn = -1; sgn <= 1; sgn += 2)
            {
                bool got = false;
                for (int di = 0; di < dists.Length && !got; di++)
                    for (int bi = 0; bi < back.Length && !got; bi++)
                    {
                        Vector3 p = far + side * (sgn * dists[di]) + ax * back[bi];
                        p.y = far.y;
                        LotLocation l = LotLocation.Invalid;
                        ulong id = World.GetLotLocation(p, ref l);
                        if (id != lotId || l == LotLocation.Invalid || l.mRoom != lf.mRoom || l.mLevel != lf.mLevel) continue;
                        if (World.GetTerrainType(p) != TerrainType.LotFloor) continue;
                        if (!World.HasPuddle(id, l)) PuddleManager.AddPuddle(p);
                        if (!Terrain.MopPuddle.TestMoppingTile(p)) continue;
                        wet.Add(p);
                        got = true;
                    }
                if (!got) why += " side " + sgn + ": no point 0.9-1.4 m beside the lane end in the far room on a floor with a puddle EA's TestMoppingTile accepts;";
            }
            if (wet.Count == 0) why += " the lane end reads terrain " + World.GetTerrainType(far) + " (level-0 read " + (TerrainType)World.GetTerrainType(far.x, far.z, 0) + ");";
            sLpcStHolder = h.ObjectId.Value;
            sLpcStWaiter = w.ObjectId.Value;
            sLpcStEnd = far;
            sLpcStSpot = far;
            sLpcStGoal = goal;
            if (wet.Count == 0) return "staged false: no puddle beside the " + sLpcStSpotName + " " + V(far) + " of " + best.GetType().Name + ":" + why;
            h.SetForward(wet[0] - far);
            string tried;
            bool queued = LpcMopOrder(h, lotId, wet, far.y, auto, out tried);
            return "staged " + (queued ? "true" : "false") + ": mopper " + h.FullName + " on the " + sLpcStSpotName + " " + V(far) + " of " + best.GetType().Name + " 0x" + best.ObjectId.Value.ToString("X")
                + " (plans plain/BlockedByPeople:" + table + ")" + ", puddles " + wet.Count + (queued ? ", MopPuddle queued" : ", MopPuddle refused") + " (" + tried + ")" + (why.Length > 0 ? " (skipped:" + why + ")" : "")
                + ", waiter " + w.FullName + " at " + V(wAt) + ", goal " + V(goal);
        }

        static string sLpcStSpotName = "far end";

        // The waiter's own route to the goal planned from where it stands (no walk); the result type as a number (18 = portal locked).
        static int LpcProbePlan(Sim w, Vector3 goal, bool people)
        {
            Route r = w.CreateRoute();
            if (people) r.SetOption(Route.RouteOption.BlockedByPeople, true);
            return (int)r.PlanToPoint(goal).mType;
        }

        // probe: the staged waiter's plan to the goal now (plain and BlockedByPeople), with the holder where it stands.
        static string LpcProbe()
        {
            Sim h = LpcSim(sLpcStHolder), w = LpcSim(sLpcStWaiter);
            if (h == null || w == null) return "probe: stage first";
            return "probe: plan " + LpcProbePlan(w, sLpcStGoal, false) + " (people " + LpcProbePlan(w, sLpcStGoal, true) + "), holder " + h.FullName + " "
                + (h.CurrentInteraction != null ? h.CurrentInteraction.GetType().Name : "none") + " at " + V(h.Position) + ", " + LinNear(h.Position, sLpcStEnd).ToString("0.00") + " m from the " + sLpcStSpotName;
        }

        // EA's MopPuddle for h on one of the puddles, the way the player's click orders it: the entry from Terrain's own list
        // (GetAllInteractionsForActor; a hand-made pair when the list has none), the hit a LotTerrain hit on the tile.
        // laneplanclip1211 VOID d (2026-12-11): "MopPuddle refused by the queue". [verified, decompiled] InteractionQueue.Add
        // refuses only when entry.Test() fails (InsertInteraction); TerrainInteraction keeps the Hit in that test
        // (InteractionGameObjectHit.GetInteractionParameters), and MopPuddle's Definition.Test passes only when
        // Terrain.MopPuddle.TestMoppingTile(hit) holds: World.GetTerrainType(hit) == LotFloor and World.HasPuddle on the
        // hit's own tile. World.GetWorldPosition gives the tile's point at a height that need not be the floor's (inferred:
        // read the reason below), so each puddle is tried at the lane end's floor height first, then at that point. The
        // definition's Test runs first with a tooltip; every refusal names its result, tooltip and the tile reads.
        // auto (mopauto, docs/705): the same order as h's own autonomous pick (Autonomous priority and flag), not the player's.
        static bool LpcMopOrder(Sim h, ulong lotId, List<Vector3> wet, float floorY, bool auto, out string tried)
        {
            tried = "";
            InteractionObjectPair iop = null;
            List<InteractionObjectPair> all = Terrain.Singleton.GetAllInteractionsForActor(h);
            if (all != null)
                foreach (InteractionObjectPair x in all)
                    if (x != null && x.InteractionDefinition == Terrain.MopPuddle.Singleton) { iop = x; break; }
            tried = iop != null ? "Terrain's entry" : "hand-made pair (Terrain lists no MopPuddle for " + h.FirstName + ")";
            if (iop == null) iop = new InteractionObjectPair(Terrain.MopPuddle.Singleton, Terrain.Singleton);
            foreach (Vector3 c in wet)
                for (int k = 0; k < 2; k++)
                {
                    Vector3 pt = k == 0 ? new Vector3(c.x, floorY, c.z) : c;
                    if (k == 1 && Math.Abs(c.y - floorY) < 0.01f) continue;
                    GameObjectHit hit = new GameObjectHit(GameObjectHitType.LotTerrain);
                    hit.mPoint = pt;
                    hit.mId = lotId;
                    InteractionInstanceParameters ip = new InteractionInstanceParameters(iop, h, new InteractionPriority(auto ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected),
                        AutonomySearchType.None, auto ? InteractionFlags.Autonomous : InteractionFlags.UserDirected, hit, null, false);
                    GreyedOutTooltipCallback tip = null;
                    InteractionTestResult r = iop.InteractionDefinition.Test(ref ip, ref tip);
                    LotLocation l = LotLocation.Invalid;
                    ulong id = World.GetLotLocation(pt, ref l);
                    string tile = "terrain " + World.GetTerrainType(pt) + ", puddle " + (id != 0 && World.HasPuddle(id, l));
                    if (!IUtil.IsPass(r))
                    {
                        string t = "";
                        if (tip != null) try { t = ": " + tip(); } catch (ResetException) { throw; } catch (Exception) { }
                        tried += "; " + V(pt) + " test " + r + t + " (" + tile + ")";
                        continue;
                    }
                    InteractionInstance ia = iop.InteractionDefinition.CreateInstanceFromParameters(ref ip);
                    if (ia != null && h.InteractionQueue.Add(ia)) { tried += "; queued at " + V(pt) + " (" + tile + ")"; return true; }
                    tried += "; " + V(pt) + " test passed, the queue refused it (" + tile + ")";
                }
            return false;
        }

        // call: EA's Phone.CallChat (CreateDirectCall) on the phone in a holder's inventory (EA's GrantCellPhone first when it
        // carries none). laneplanclip1211 VOID b (2026-12-11): Cornelia Goth's call was refused while Judy Bunch's (the first
        // load) queued, so the holder pick decided the run. [verified, decompiled Phone.Call.CallDefinition.Test] an
        // autonomous call needs: not the world lot, the hour between PhoneService.HourItsTooEarlyToCall and ...TooLateToCall,
        // a relationship with a Sim CanCallSim allows (not on the same lot), the phone usable (child or older); PhoneCell's
        // TestPerPhone refuses during a fire on the lot. Candidates in a fixed order: the staged holder first, then the other
        // instantiated adult NPCs by distance to the spot (ties by object id); callees: the holder's relationships first, then
        // any Sim it may call (by description id); each pair as its own pick (autonomous), then as a non-autonomous call at
        // Autonomous priority (no relationship or hour test; still not a player's order). A new holder is set on the staged
        // spot, the one it replaces back where it stood. Every refusal is named; "call: none" (HOLLOW) only when none passes.
        static Vector3 sLpcStSpot = Vector3.Invalid, sLpcStFrom = Vector3.Invalid;

        static string LpcCallWhy(Sim h, Phone ph, bool auto, bool hasCallable)
        {
            if (h.LotCurrent != null && h.LotCurrent.IsFireOnLot()) return "a fire on the lot";
            if (!ph.IsUsableBy(h)) return "phone not usable";
            if (auto && (h.LotCurrent == null || h.LotCurrent.IsWorldLot)) return "autonomous: on the world lot";
            float hr = SimClock.HoursPassedOfDay;
            if (auto && (hr < Sims3.Gameplay.Controllers.PhoneService.HourItsTooEarlyToCall || hr >= Sims3.Gameplay.Controllers.PhoneService.HourItsTooLateToCall)) return "autonomous: hour " + hr.ToString("0.0");
            if (auto && !hasCallable) return "autonomous: no relationship with a Sim it may call";
            return "the queue refused it (test or queue state)";
        }

        static List<SimDescription> LpcCallees(Sim h, out bool related)
        {
            List<SimDescription> to = new List<SimDescription>();
            related = false;
            foreach (Relationship r in h.SocialComponent.Relationships)
            {
                SimDescription d = r != null ? r.GetOtherSimDescription(h.SimDescription) : null;
                if (d == null || to.Contains(d) || !Phone.Call.CanCallSim(h.SimDescription, d, true, false, false)) continue;
                to.Add(d);
                related = true;
                if (to.Count >= 2) break;
            }
            List<SimDescription> rest = new List<SimDescription>();
            foreach (Household hh in Household.sHouseholdList)
                if (hh != null)
                    foreach (SimDescription d in hh.AllSimDescriptions)
                        if (d != null && d != h.SimDescription && d.IsHuman && d.TeenOrAbove && !to.Contains(d) && Phone.Call.CanCallSim(h.SimDescription, d, true, false, false)) rest.Add(d);
            rest.Sort(delegate(SimDescription a, SimDescription b) { return a.SimDescriptionId.CompareTo(b.SimDescriptionId); });
            for (int i = 0; i < rest.Count && to.Count < 3; i++) to.Add(rest[i]);
            return to;
        }

        static string LpcCall()
        {
            Sim first = LpcSim(sLpcStHolder), w = LpcSim(sLpcStWaiter);
            if (first == null || first.HasBeenDestroyed || w == null || !BuValid(sLpcStSpot)) return "call: stage first";
            Type t = typeof(Phone).GetNestedType("CallChat", BindingFlags.Public | BindingFlags.NonPublic);
            MethodInfo mi = t != null ? t.GetMethod("CreateDirectCall", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static) : null;
            if (mi == null) return "call: Phone.CallChat.CreateDirectCall not found";
            List<Sim> cands = new List<Sim>();
            cands.Add(first);
            List<Sim> others = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != first && s != w && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.YoungAdultOrAbove
                    && !s.IsInActiveHousehold && !s.IsSelectable && s.InteractionQueue != null && s.SocialComponent != null) others.Add(s);
            Vector3 spot = sLpcStSpot;
            others.Sort(delegate(Sim a, Sim b) { int c = (a.Position - spot).Length().CompareTo((b.Position - spot).Length()); return c != 0 ? c : a.ObjectId.Value.CompareTo(b.ObjectId.Value); });
            for (int i = 0; i < others.Count && cands.Count < 6; i++) cands.Add(others[i]);
            string tried = "";
            foreach (Sim h in cands)
            {
                if (h != LpcSim(sLpcStHolder))
                {
                    Sim old = LpcSim(sLpcStHolder);
                    if (old != null && !old.HasBeenDestroyed) { old.InteractionQueue.CancelAllInteractions(); if (BuValid(sLpcStFrom)) old.SetPosition(sLpcStFrom); }
                    sLpcStFrom = h.Position;
                    h.InteractionQueue.CancelAllInteractions();
                    h.SetPosition(spot);
                    sLpcStHolder = h.ObjectId.Value;
                }
                Phone ph = h.Inventory.Find<Phone>();
                if (ph == null) { h.GrantCellPhone(false, false); ph = h.Inventory.Find<Phone>(); }
                if (ph == null) { tried += h.FullName + ": no phone; "; continue; }
                bool related;
                List<SimDescription> to = LpcCallees(h, out related);
                if (to.Count == 0) { tried += h.FullName + ": nobody it may call; "; continue; }
                for (int mode = 0; mode < 2; mode++)
                    foreach (SimDescription d in to)
                    {
                        bool auto = mode == 0;
                        InteractionDefinition def = mi.Invoke(null, new object[] { d }) as InteractionDefinition;
                        if (def == null) return "call: CreateDirectCall gave no definition";
                        InteractionInstance ia = def.CreateInstance(ph, h, new InteractionPriority(InteractionPriorityLevel.Autonomous), auto, true);
                        if (h.InteractionQueue.Add(ia))
                        {
                            string line = "call: CallChat queued for " + h.FullName + " -> " + d.FullName + " on " + ph.GetType().Name + (auto ? " (its own pick)" : " (non-autonomous, Autonomous priority)")
                                + " at " + V(h.Position) + (tried.Length > 0 ? "; refused before: " + tried : "");
                            LpcLine("repro " + line);
                            return line;
                        }
                        tried += h.FullName + " -> " + d.FullName + (auto ? " auto" : " directed") + ": " + LpcCallWhy(h, ph, auto, related) + "; ";
                    }
            }
            LpcLine("repro call: none: " + tried);
            return "call: none passed EA's CallChat test: " + tried;
        }

        // go: the staged waiter's Go Here to the goal as the player's order (Terrain.GoHere, UserDirected, the clicked point set).
        // goauto (docs/705, the retired laneholderpush-force): the same walk as the waiter's own autonomous pick (Autonomous priority, the
        // holder's level: EA's door push at the waiter's priority is refused, the case laneholderpush answers).
        static string LpcGo(bool auto)
        {
            Sim w = LpcSim(sLpcStWaiter);
            if (w == null || !BuValid(sLpcStGoal)) return "go: stage first";
            InteractionInstance ii = Terrain.GoHere.GetSingleton(w, sLpcStGoal).CreateInstance(Terrain.Singleton, w,
                new InteractionPriority(auto ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), auto, true);
            Terrain.GoHere gh = ii as Terrain.GoHere;
            if (gh != null) gh.SetDestination(sLpcStGoal, false);
            FieldInfo f = ii.GetType().GetField("Hit", BindingFlags.Public | BindingFlags.Instance);
            if (f != null && f.FieldType == typeof(GameObjectHit))
            {
                Lot at = LotManager.GetLotAtPoint(sLpcStGoal);
                GameObjectHit hit = new GameObjectHit(at != null && !at.IsWorldLot ? GameObjectHitType.LotTerrain : GameObjectHitType.Terrain);
                hit.mPoint = sLpcStGoal;
                hit.mId = at != null ? at.LotId : 0;
                f.SetValue(ii, hit);
            }
            return "go: GoHere" + (auto ? " (autonomous) " : " ") + (w.InteractionQueue.Add(ii) ? "queued" : "refused") + " for " + w.FullName + " to " + V(sLpcStGoal);
        }

        // where: the staged Sims now (setup gates and the arm's verdict).
        static string LpcWhere()
        {
            Sim h = LpcSim(sLpcStHolder), w = LpcSim(sLpcStWaiter);
            if (h == null || w == null) return "where: stage first";
            InteractionInstance hi = h.CurrentInteraction;
            return "where: holder " + h.FullName + " " + (hi != null ? hi.GetType().Name : "none") + " on_end=" + (LinNear(h.Position, sLpcStEnd) < LanePlanClipCore.kLaneRadius)
                + " at " + V(h.Position) + "; waiter " + w.FullName + " at " + V(w.Position) + " goal_dist " + LinNear(w.Position, sLpcStGoal).ToString("0.0")
                + " reached=" + (LinNear(w.Position, sLpcStGoal) < 1f)
                + " holder_auto=" + (hi != null && hi.Autonomous && hi.GetPriority().Level <= InteractionPriorityLevel.Autonomous);
        }

        static string LpcCounters()
        {
            int[] c = PatchCounters();
            return "laneplanclip (switch " + (ShortcutOn("laneplanclip") ? "on" : "off") + ", household " + (ShortcutOn("laneplancliphh") ? "on" : "off") + ", hooked at load "
                + (sLpcOn ? "yes" : "no") + "): cases " + c[kLpcCases] + ", clip walks " + c[kLpcClipped] + " (household " + c[kLpcHousehold] + ", player's orders " + c[kLpcOrders]
                + "), off: would clip " + c[kLpcWould] + "; kept: lock or privacy " + c[kLpcLocked] + ", exempt " + c[kLpcExempt] + ", no plan " + c[kLpcNoPlan]
                + ", end on a Sim or crib or a walk to a holder " + c[kLpcEndRefused] + ", cooling " + c[kLpcCooling] + "; walk stopped " + c[kLpcStopped] + ", stepped off a Sim at the end " + c[kLpcStepOff]
                + ", errors " + c[kLpcErrors] + (sLpcLastError.Length > 0 ? " (" + sLpcLastError + ")" : "");
        }

        // LanePlanClipCheck run: the rules with controls (read-only). result: counters and the last line. stage:/mop:/call/go/where: repro aids.
        public static object LanePlanClipCheck(string what)
        {
            if (what == "result") return LpcCounters() + "; last: " + (sLpcLast.Length > 0 ? sLpcLast : "none");
            if (what != null && what.StartsWith("stage:", StringComparison.Ordinal)) return LpcStage(what.Substring(6));
            if (what != null && what.StartsWith("mop:", StringComparison.Ordinal)) return LpcStageMop(what.Substring(4), false);
            if (what != null && what.StartsWith("mopauto:", StringComparison.Ordinal)) return LpcStageMop(what.Substring(8), true);
            if (what == "call") return LpcCall();
            if (what == "go") return LpcGo(false);
            if (what == "goauto") return LpcGo(true);
            if (what == "where") return LpcWhere();
            if (what == "probe") return LpcProbe();
            if (what != "run") return "laneplanclip <run|result|stage:Waiter Name|mop:Waiter Name:Holder Name|mopauto:Waiter Name:Holder Name|call|go|goauto|where|probe>";
            const int k18 = LanePlanClipCore.kPortalLocked;
            bool bug = LanePlanClipCore.Decide(k18, 1, false, false, true, false, true, false, -1f) == LanePlanClipCore.kGo
                && LanePlanClipCore.Decide(k18, 1, false, false, true, true, true, true, -1f) == LanePlanClipCore.kGo
                && LanePlanClipCore.EndOk(true, false, false) && LanePlanClipCore.After(true, false) == LanePlanClipCore.kArrived;
            bool controls = LanePlanClipCore.Decide(16, 1, false, false, true, false, true, false, -1f) == LanePlanClipCore.kNotCase
                && LanePlanClipCore.Decide(k18, 0, false, false, true, false, true, false, -1f) == LanePlanClipCore.kNotCase
                && LanePlanClipCore.Decide(k18, 1, true, false, true, false, true, false, -1f) == LanePlanClipCore.kLocked
                && LanePlanClipCore.Decide(k18, 1, false, true, true, false, true, false, -1f) == LanePlanClipCore.kPrivacy
                && LanePlanClipCore.Decide(k18, 1, false, false, true, true, true, false, -1f) == LanePlanClipCore.kExempt
                && LanePlanClipCore.Decide(k18, 1, false, false, false, false, true, false, -1f) == LanePlanClipCore.kExempt
                && LanePlanClipCore.Decide(k18, 1, false, false, true, false, false, false, -1f) == LanePlanClipCore.kWould
                && LanePlanClipCore.Decide(k18, 1, false, false, true, false, true, false, 0.5f) == LanePlanClipCore.kCooling
                && !LanePlanClipCore.Holder(true, false, 0) && !LanePlanClipCore.Holder(false, true, 0) && !LanePlanClipCore.Holder(false, false, LanePlanClipCore.kMaxHolders)
                && !LanePlanClipCore.EndOk(false, false, false) && !LanePlanClipCore.EndOk(true, true, false) && !LanePlanClipCore.EndOk(true, false, true)
                && LanePlanClipCore.After(true, true) == LanePlanClipCore.kStepOff && LanePlanClipCore.After(false, false) == LanePlanClipCore.kStopped
                && LanePlanClipCore.ToHolder(LanePlanClipCore.kGo, true) == LanePlanClipCore.kToHolder && LanePlanClipCore.ToHolder(LanePlanClipCore.kGo, false) == LanePlanClipCore.kGo
                && !LanePlanClipCore.ReadsPrivacy(LanePlanClipCore.PrivacyRoom(true, true, 15), 6) && LanePlanClipCore.ReadsPrivacy(LanePlanClipCore.PrivacyRoom(true, true, 15), 15)
                && LanePlanClipCore.ReadsPrivacy(LanePlanClipCore.PrivacyRoom(false, true, -1), 6);
            return "laneplanclip check: a portal-locked plan with a lane holder and no lock clips=" + bug + "; controls (other result, no holder, lock, privacy, household, pet, off, cooling, holder rule, end rule, after, walk to a holder, privacy room)="
                + controls + "; " + LpcCounters();
        }
    }
}
