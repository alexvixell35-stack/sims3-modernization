using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // The clip engine of tendclip (TendSkip.cs, docs/895 §2, §2a, §2b). A route whose plan failed: (1) the shared grace
    // (HhGraceMs, 2-3 s), then the same plan again; (2) the plan with only the objects that block it ignored
    // (Route.AddObjectToIgnoreForRoute: the planner's named blocker, else the object within `near` of the place closest to
    // the Sim-place line; at most TendClipCore.kMaxIgnored; never Sims, doors / stairs / any portal, cribs or the chore's own
    // target; no PassThroughObjects, so walls, locked doors and Sims still block), kept only when it ends within endMax of
    // the place, its level, on no Sim and in no crib; (3) otherwise the route as it was (ignores removed, the failed plan
    // result back). Plans only; the caller walks. No teleport.
    // A plan that failed "destination portal locked" (18) is read first (CcPortalLock, TendClipCore.PortalLock): a door the
    // Sim's door rule refuses (a player-set lock, a hidden room) or a privacy situation that holds for him keeps EA's
    // answer; with no lock the 18 is an occupied lane end (docs/895 §2a/§2b: a footprint on a door's lane end fails the
    // native lane cell test; that test skips the route's ignored objects, but it keeps each cell's answer in the routing
    // world's search scratch, which only a search clears), so step (2) looks first at objects within kCcLaneNear of the
    // doors into the place's room, and a replan after a plan that failed in the goal step (18, 10-15) is preceded by one
    // probe plan of the Sim in his own room that reaches the search (CcFlushGoalCache; s2871-s2873: without it the fridge
    // on the closet door's lane end stayed "covered" in every replan, cases=1, clip=0, kept=1). Other results try those
    // doors last, when nothing near the place is left to ignore.
    public static partial class Fixes
    {
        const float kCcLaneNear = 1.5f;      // an 18 with no lock: objects this close to a door into the place's room may cover its lane ends

        static bool CcCrib(Lot lot, Vector3 p)
        {
            if (lot == null) return false;
            foreach (Sims3.Gameplay.Objects.Beds.Crib c in lot.GetObjects<Sims3.Gameplay.Objects.Beds.Crib>())
                if (c != null && !c.HasBeenDestroyed && BuFlat(c.Position, p) < 0.9f && Math.Abs(c.Position.y - p.y) < 1f) return true;
            return false;
        }

        static bool CcIgnorable(GameObject o, Vector3 at, Predicate<GameObject> isTarget, List<ObjectGuid> ignored)
        {
            if (o == null || o.HasBeenDestroyed) return false;
            return TendClipCore.Ignorable(o is Sim, isTarget(o), o.PortalComponent != null, o is Sims3.Gameplay.Objects.Beds.Crib,
                o.InWorld && !o.InInventory && Math.Abs(o.Position.y - at.y) < 1f, ignored.Contains(o.ObjectId), ignored.Count);
        }

        // the next object to ignore: the planner's blocker, else the object near the place closest to the Sim-place line, else
        // the object nearest a door into the place's room (`doors`; tried first when doorsFirst: an 18 that is an occupied lane
        // end, docs/895 §2a). Null = nothing left.
        static GameObject CcNextBlocker(Sim sim, Vector3 at, Lot lot, Predicate<GameObject> isTarget, RoutePlanResult pr, float near, List<ObjectGuid> ignored,
            List<GameObject> doors, bool doorsFirst)
        {
            GameObject named = pr.mBlockerObjectId != 0 ? GameObject.GetObject(new ObjectGuid(pr.mBlockerObjectId)) as GameObject : null;
            if (CcIgnorable(named, at, isTarget, ignored)) return named;
            GameObject best = doorsFirst ? CcNearDoors(lot, isTarget, ignored, doors) : null;
            if (best != null) return best;
            float bestD = float.MaxValue;
            Vector3 a = sim.Position;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>(at, near))
            {
                if (!CcIgnorable(o, at, isTarget, ignored) || o.LotCurrent != lot) continue;
                float d = CcSegDist(o.Position, a, at);
                if (d < bestD) { bestD = d; best = o; }
            }
            return best ?? (doorsFirst ? null : CcNearDoors(lot, isTarget, ignored, doors));
        }

        // the ignorable object nearest one of `doors` (within kCcLaneNear, on the door's level): what may cover its lane ends
        static GameObject CcNearDoors(Lot lot, Predicate<GameObject> isTarget, List<ObjectGuid> ignored, List<GameObject> doors)
        {
            GameObject best = null;
            float bestD = float.MaxValue;
            if (doors != null)
                foreach (GameObject door in doors)
                    foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>(door.Position, kCcLaneNear))
                    {
                        if (!CcIgnorable(o, door.Position, isTarget, ignored) || o.LotCurrent != lot) continue;
                        float d = BuFlat(o.Position, door.Position);
                        if (d < bestD) { bestD = d; best = o; }
                    }
            return best;
        }

        static float CcSegDist(Vector3 p, Vector3 a, Vector3 b)
        {
            float vx = b.x - a.x, vz = b.z - a.z, l2 = vx * vx + vz * vz;
            float t = l2 > 1e-6f ? ((p.x - a.x) * vx + (p.z - a.z) * vz) / l2 : 0f;
            if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
            float dx = a.x + t * vx - p.x, dz = a.z + t * vz - p.z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        // The grace: the Sim stands HhGraceMs (real time). False = cancelled, reset or destroyed meanwhile.
        static bool CcGrace(Sim sim)
        {
            int t0 = System.Environment.TickCount, ms = HhGraceMs(sim);  // npcclipgrace: the waiter's own grace
            for (int i = 0; i < 2000 && System.Environment.TickCount - t0 < ms; i++)
            {
                Simulator.Sleep(10);
                if (sim.HasBeenDestroyed || sim.HasExitReason()) return false;
            }
            return true;
        }

        // Before planning r again with another object ignored, after a plan that failed in the goal step
        // (TendClipCore.GoalStepFailure): one probe plan of the Sim to a ring round where he stands, in his own room, never
        // walked (as Sim.IsPointInLotSafelyRoutable plans and drops a route). [verified, native decompile, docs/895 §2b] The
        // goal step's lane test (LotPlan_PortalPointCheck 0x6338A0 -> QuadCell_Class 0x66B600) keeps each cell's class in
        // the routing world's A* scratch keyed only by the query flags (0x10000), not by the route's ignore list, and only a
        // search clears that scratch (the planner 0x65E0D0 resets it at entry and exit, 0x625400 / 0x625420); a goal-step
        // failure runs no search, so the next plan read the lane end as covered whatever it ignored (s2871-s2873:
        // cases=1, clip=0, kept=1). The probe's own goals lie in the Sim's room, so it reaches the search and clears it.
        // True = the probe was planned (whatever its result).
        static bool CcFlushGoalCache(Sim sim, RoutePlanResult last)
        {
            if (sim == null || sim.HasBeenDestroyed || sim.RoutingComponent == null || !TendClipCore.GoalStepFailure((int)last.mType)) return false;
            Route probe = sim.RoutingComponent.CreateRoute();
            if (probe == null) return false;
            Lot lot = sim.LotCurrent;
            probe.PlanToPointRadius(sim.Position, 0.5f, RouteOrientationPreference.NoPreference, lot != null ? lot.LotId : 0UL, new int[] { sim.RoomId });
            return true;
        }

        static void CcUnignore(Route r, List<ObjectGuid> ignored)
        {
            if (r == null || ignored == null) return;
            foreach (ObjectGuid g in ignored) r.RemoveObjectToIgnoreForRoute(g);
            ignored.Clear();
        }

        // r's plan failed with `saved`. TendClipCore.kGrace: r planned again after the grace; kClip: r planned with `ignored`
        // ignored (the caller walks, then CcUnignore); kKeep: r as it was, `why` = the reason. Plans only, no walk.
        static int CcPlan(Sim sim, Route r, RoutePlanResult saved, Vector3 at, Lot lot, Predicate<GameObject> isTarget, float near, float endMax,
            List<ObjectGuid> ignored, List<GameObject> doors, bool doorsFirst, out Vector3 end, out string why)
        {
            end = Vector3.Invalid;
            why = "";
            bool graceOk = CcGrace(sim);
            RoutePlanResult pr = saved;
            if (graceOk)
            {
                pr = r.Plan();
                if (pr.Succeeded()) return TendClipCore.kGrace;
            }
            bool planned = false, endOk = false;
            int probes = 0;
            if (graceOk)
            {
                GameObject b = CcNextBlocker(sim, at, lot, isTarget, pr, near, ignored, doors, doorsFirst);
                while (b != null)
                {
                    ignored.Add(b.ObjectId);
                    r.AddObjectToIgnoreForRoute(b.ObjectId);
                    if (CcFlushGoalCache(sim, pr)) probes++;
                    pr = r.Plan();
                    if (pr.Succeeded()) { planned = true; break; }
                    b = CcNextBlocker(sim, at, lot, isTarget, pr, near, ignored, doors, doorsFirst);
                }
                if (planned)
                {
                    end = pr.mDestination;
                    endOk = TendClipCore.EndOk(BuFlat(end, at), end.y - at.y, BuSimAt(end, sim, lot), CcCrib(lot, end), endMax);
                }
            }
            if (TendClipCore.Step(false, planned, endOk) == TendClipCore.kClip) return TendClipCore.kClip;
            int nIgnored = ignored.Count;
            CcUnignore(r, ignored);
            why = !graceOk ? "cancelled in the grace" : planned ? "the walk would end off the chore's place, on a Sim or in a crib at " + BuAt(end)
                : "no plan with the blockers ignored (" + pr.mType + ", " + nIgnored + " ignored, " + probes + " probe plan(s))";
            r.PlanResult = saved;
            return TendClipCore.kKeep;
        }

        // A plan that failed 18 read for the engine (TendClipCore.PortalLock): kLocked when a door into the place's room
        // refuses this Sim (CommonDoor.IsAllowedThrough: player-set lock, hidden room, one-way), when the plan's own door
        // rule refused a door (SimRoutingComponent.LockedDoorsDuringPlan) or when a privacy situation of privacyRoom holds
        // for him (StandWaitLocked's rule); else kLaneEnd. doors = the doors into the place's room (any result: the engine's
        // last candidates, or its first for a lane end). privacyRoom: the one room of lot whose privacy situations are read
        // (EA's PrivacySituation.OnPortalPathPlan locks only a portal into its owner's room; TendClipCore.PrivacyRoom,
        // LanePlanClipCore.PrivacyRoom), LanePlanClipCore.kAnyRoom = every room of the lot, kNoRoom = none.
        static int CcPortalLock(Sim sim, RoutePlanResult pr, Lot lot, int room, int privacyRoom, out List<GameObject> doors, out string why)
        {
            return CcPortalLock(sim, pr, lot, room, LanePlanClipCore.kAnyRoom, out doors, out why);
        }

        // privacyRoom: the one room of lot whose privacy situations are read (EA's PrivacySituation.OnPortalPathPlan locks
        // only a portal into its owner's room), LanePlanClipCore.kAnyRoom = every room of the lot (tendclip), kNoRoom = none.
        static int CcPortalLock(Sim sim, RoutePlanResult pr, Lot lot, int room, int privacyRoom, out List<GameObject> doors, out string why)
        {
            doors = new List<GameObject>();
            why = "";
            if ((int)pr.mType != TendClipCore.kPortalLocked)
            {
                if (lot != null && !lot.IsWorldLot)
                    foreach (Sims3.Gameplay.Abstracts.CommonDoor d in lot.GetObjects<Sims3.Gameplay.Abstracts.CommonDoor>())
                    {
                        int[] rc = d != null && !d.HasBeenDestroyed ? d.GetRoomConnections() : null;
                        if (rc != null && rc.Length >= 2 && (rc[0] == room || rc[1] == room)) doors.Add(d);
                    }
                return TendClipCore.kNotPortal;
            }
            bool doorLocked = sim.SimRoutingComponent != null && sim.SimRoutingComponent.LockedDoorsDuringPlan.Count > 0;
            if (doorLocked) why = "a door his door rule refused in the plan";
            List<int> rooms = new List<int>();
            InteractionInstance ia = sim.InteractionQueue != null ? (sim.InteractionQueue.GetCurrentInteraction() ?? sim.InteractionQueue.TransitionInteraction) : null;
            bool gate = ia != null && StandWaitLockedCore.PrivacyLocks(true, ia.Autonomous, (int)ia.GetPriority().Level,
                (int)InteractionPriorityLevel.Privacy, (int)InteractionPriorityLevel.UserDirected);
            int all = 0, locking = 0;
            string who = "";
            if (lot != null && !lot.IsWorldLot)
                foreach (Sims3.Gameplay.Abstracts.CommonDoor d in lot.GetObjects<Sims3.Gameplay.Abstracts.CommonDoor>())
                {
                    if (d == null || d.HasBeenDestroyed) continue;
                    int[] rc = d.GetRoomConnections();
                    if (rc == null || rc.Length < 2) continue;
                    if (rc[0] == room || rc[1] == room)
                    {
                        doors.Add(d);
                        if (!d.IsAllowedThrough(sim)) { doorLocked = true; if (why.Length == 0) why = d.GetType().Name + " lock " + d.LockType + " refuses him"; }
                    }
                    if (lot.HasPrivacySituation)
                        for (int k = 0; k < 2; k++)
                            if (!rooms.Contains(rc[k]) && LanePlanClipCore.ReadsPrivacy(privacyRoom, rc[k])) { rooms.Add(rc[k]); SwlRoom(sim, lot, rc[k], gate, ref all, ref locking, ref who); }
                }
            if (locking > 0 && why.Length == 0) why = "privacy: " + who;
            int k18 = TendClipCore.PortalLock((int)pr.mType, doorLocked, locking);
            if (k18 == TendClipCore.kLaneEnd) why = doors.Count + " door(s) into room " + room;
            return k18;
        }
    }
}
