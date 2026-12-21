using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // The clip engine (docs/895 §5, §9), shared by tendclip (TendSkip.cs: plants) and choreclip (below: the other ring and
    // jig chores). A route whose plan failed: (1) the shared grace (HhGraceMs, 2-3 s), then the same plan again; (2) the plan
    // with only the objects that block it ignored (Route.AddObjectToIgnoreForRoute: the planner's named blocker, else the
    // object within `near` of the place closest to the Sim-place line; at most TendClipCore.kMaxIgnored; never Sims, doors /
    // stairs / any portal, cribs or the chore's own target; no PassThroughObjects, so walls, locked doors and Sims still
    // block), kept only when it ends within endMax of the place, its level, on no Sim and in no crib; (3) otherwise the route
    // as it was (ignores removed, the failed plan result back). Plans only; the caller walks. No teleport.
    // A plan that failed "destination portal locked" (18) is read first (CcPortalLock, TendClipCore.PortalLock): a door the
    // Sim's door rule refuses (a player-set lock, a hidden room) or a privacy situation that holds for him keeps EA's
    // answer; with no lock the 18 is an occupied lane end (docs/895 §9a/§9b: a footprint on a door's lane end fails the
    // native lane cell test; that test skips the route's ignored objects, but it keeps each cell's answer in the routing
    // world's search scratch, which only a search clears), so step (2) looks first at objects within kCcLaneNear of the
    // doors into the place's room, and a replan after a plan that failed in the goal step (18, 10-15) is preceded by one
    // probe plan of the Sim in his own room that reaches the search (CcFlushGoalCache; s2871-s2873: without it the fridge
    // on the closet door's lane end stayed "covered" in every replan, cases=1, clip=0, kept=1). Other results try those
    // doors last, when nothing near the place is left to ignore (s2854's trash plan failed 10).
    //
    // choreclip / chorecliphh (docs/895 §9, default off; hh only with choreclip). A player's wish: more chores like the
    // boxed-in plant that a short clip after the grace would fix. [verified, decompiled] These chores walk to a ring or to
    // their own jig, not to the target's routing slot, so blockeduse's slot rules never take them, and reachuse only walks a
    // normal plan (no plan = kept): mopping (Terrain.Mopping.RouteToPuddle: a ring from 1 m in the puddle's room, then the
    // same without the footprint test), picking up or cleaning away a thing on the floor (CarrySystem.PickUp /
    // RouteToObjectRadius: trash and ash piles, newspapers, dishes, toys put away), raking (LeafPile.Rake.Run: the jig it
    // placed on the leaf tile, RouteToSlot of the jig) and fire pit chores (FirePit.RouteToFireplace: a ring at 1.1 m). All
    // end in SimRoutingComponent.DoRoute; a failed plan there runs the route-fail walk and the chore ends (the rake: its
    // tile is what rakeskip then remembers). EA's rings have no outer bound in the target's room, so these fail when no
    // place of the room can be reached (a door tile or a passage closed by an object, a replan on the way) or at the rake's
    // fixed jig.
    // Fix: a step of BlockedUse.cs's DoRoute chain after reachuse (RouteChore): the failed plan of a Sim whose running
    // interaction is of these kinds and whose route goes to that interaction's target (the first plan or a replan that
    // ended the walk with no exit reason) gets the engine above; a planned walk is walked, else the chain goes on (the
    // game's answer). Plants stay tendclip's, fires reachuse's, routing slots blockeduse's. With rakeskip on, a rake
    // clips first and remembers its tile only when the clip did not reach it. A case that was kept is not tried again for
    // kCcCoolMinutes (no grace on every replan of the same chore). The player's target is never changed.
    // Scope: choreclip = Sims the player does not control, chorecliphh = household and selected Sims (needs choreclip).
    // Humans only, never on the world lot. Off = compare mode: a failed plan of these kinds counts as "would". The step is
    // a no-op unless choreclip is on at load (Instantiator.kChoreClip). Counters 8660-8672: cases / grace walks / clip walks
    // / kept / would / exempt / walk stopped / errors / cooling / clip walks per kind (floor, small, rake, fire pit).
    // Check: ChoreClipCheck.
    public static partial class Fixes
    {
        const int kCcCases = 8660, kCcGrace = 8661, kCcClip = 8662, kCcKept = 8663, kCcWould = 8664, kCcExempt = 8665, kCcStopped = 8666, kCcErrors = 8667,
            kCcCooling = 8668, kCcFloor = 8669, kCcSmall = 8670, kCcRake = 8671, kCcFirePit = 8672;
        const float kCcNear = 2.5f;          // choreclip: objects this close to the place (flat) may be the ones that close it (a door tile 2 m off)
        const float kCcLaneNear = 1.5f;      // an 18 with no lock: objects this close to a door into the place's room may cover its lane ends
        const float kCcCoolMinutes = 30f;
        const int kCcMaxCool = 256;
        static readonly Dictionary<ulong, long> sCcCool = new Dictionary<ulong, long>();
        static FieldInfo sCcJigField;
        static bool sCcJigRead;
        static string sCcLast = "none";
        static int sChcLines;

        // ---- the engine ----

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
        // end, docs/895 §9a). Null = nothing left.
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
            int t0 = System.Environment.TickCount, ms = HhGraceMs();
            for (int i = 0; i < 2000 && System.Environment.TickCount - t0 < ms; i++)
            {
                Simulator.Sleep(10);
                if (sim.HasBeenDestroyed || sim.HasExitReason()) return false;
            }
            return true;
        }

        // Before planning r again with another object ignored, after a plan that failed in the goal step
        // (TendClipCore.GoalStepFailure): one probe plan of the Sim to a ring round where he stands, in his own room, never
        // walked (as Sim.IsPointInLotSafelyRoutable plans and drops a route). [verified, native decompile, docs/895 §9b] The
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
            string names = "";
            if (graceOk)
            {
                GameObject b = CcNextBlocker(sim, at, lot, isTarget, pr, near, ignored, doors, doorsFirst);
                while (b != null)
                {
                    ignored.Add(b.ObjectId);
                    r.AddObjectToIgnoreForRoute(b.ObjectId);
                    names += (names.Length > 0 ? "; " : "") + b.GetType().Name + " 0x" + b.ObjectId.Value.ToString("X") + " at " + BuAt(b.Position);
                    if (CcFlushGoalCache(sim, pr)) probes++;
                    pr = r.Plan();
                    if (pr.Succeeded()) { planned = true; break; }
                    b = CcNextBlocker(sim, at, lot, isTarget, pr, near, ignored, doors, doorsFirst);
                }
                if (planned)
                {
                    end = pr.mDestination;
                    endOk = ChoreClipCore.EndOk(BuFlat(end, at), end.y - at.y, BuSimAt(end, sim, lot), CcCrib(lot, end), endMax);
                }
            }
            if (TendClipCore.Step(false, planned, endOk) == TendClipCore.kClip) { why = "ignored " + names; return TendClipCore.kClip; }
            int nIgnored = ignored.Count;
            CcUnignore(r, ignored);
            why = !graceOk ? "cancelled in the grace" : planned ? "the walk would end off the chore's place, on a Sim or in a crib at " + BuAt(end)
                : "no plan with the blockers ignored (" + pr.mType + ", " + nIgnored + " ignored, " + probes + " probe plan(s))";
            // which objects were ignored and where the last plan stopped (clipr1210c: the kept line named neither; a search's 16 names
            // the wall nearest the goal it reached, outside the closet when its way in stayed shut)
            if (graceOk && nIgnored > 0) why += ", ignored " + names;
            if (graceOk && pr.mBlockerType != RouteBlockerType.None) why += ", last blocker " + pr.mBlockerType + " at " + BuAt(pr.mBlockerLocation);
            r.PlanResult = saved;
            return TendClipCore.kKeep;
        }

        // A plan that failed 18 read for the engine (TendClipCore.PortalLock): kLocked when a door into the place's room
        // refuses this Sim (CommonDoor.IsAllowedThrough: player-set lock, hidden room, one-way), when the plan's own door
        // rule refused a door (SimRoutingComponent.LockedDoorsDuringPlan) or when a privacy situation behind any door of
        // the lot holds for him (StandWaitLocked's rule); else kLaneEnd. doors = the doors into the place's room (any result:
        // the engine's last candidates, or its first for a lane end).
        static int CcPortalLock(Sim sim, RoutePlanResult pr, Lot lot, int room, out List<GameObject> doors, out string why)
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
                            if (!rooms.Contains(rc[k])) { rooms.Add(rc[k]); SwlRoom(sim, lot, rc[k], gate, ref all, ref locking, ref who); }
                }
            if (locking > 0 && why.Length == 0) why = "privacy: " + who;
            int k18 = TendClipCore.PortalLock((int)pr.mType, doorLocked, locking);
            if (k18 == TendClipCore.kLaneEnd) why = doors.Count + " door(s) into room " + room;
            return k18;
        }

        // ---- choreclip / chorecliphh ----

        sealed class CcCase
        {
            public int Kind; public Vector3 At; public Lot Lot; public GameObject Target, Jig; public RoutePlanResult Saved;
            public readonly List<ObjectGuid> Ignored = new List<ObjectGuid>(); public string Head; public List<GameObject> Doors; public bool LaneEnd;
        }

        static void CcLine(string s)
        {
            sCcLast = s;
            if (sChcLines++ < kTsLineMax) DiagLine("choreclip: " + s);
        }

        // the rake's jig (LeafPile.Rake.mJig, private): the object its route goes to
        static GameObject CcJig(InteractionInstance ia)
        {
            if (!sCcJigRead)
            {
                sCcJigRead = true;
                sCcJigField = typeof(LeafPile.Rake).GetField("mJig", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            }
            return sCcJigField != null ? sCcJigField.GetValue(ia) as GameObject : null;
        }

        // Does the route hold a slot destination of object o?
        static bool CcSlotOf(Route r, GameObject o)
        {
            BuRec rec;
            if (o == null || !sBuRecs.TryGetValue(r.Handle, out rec)) return false;
            for (int i = 0; i < rec.N; i++)
                if (rec.D[i] != null && ReferenceEquals(rec.D[i].mTargetObject, o)) return true;
            return false;
        }

        static ulong CcCoolKey(Sim sim, Vector3 at)
        {
            return sim.ObjectId.Value ^ ((ulong)(long)(at.x * 2f) * 73856093UL) ^ ((ulong)(long)(at.z * 2f) * 19349663UL) ^ ((ulong)(long)at.y * 83492791UL) ^ 0x5bd1e995UL;
        }

        static int CcKindCounter(int kind)
        {
            return kind == ChoreClipCore.kFloor ? kCcFloor : kind == ChoreClipCore.kSmall ? kCcSmall : kind == ChoreClipCore.kRake ? kCcRake : kCcFirePit;
        }

        // A failed plan of a choreclip kind. Null = not choreclip's (or off, exempt, cooling): the chain goes on. Reads and counts.
        static CcCase CcBegin(Sim sim, Route r, bool afterWalk)
        {
            if (!Instantiator.kChoreClip || sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || r.ExecutionFromNonSimTaskIsSafe) return null;
            RoutePlanResult pr = r.PlanResult;
            InteractionInstance ia = sim.CurrentInteraction;
            if (ia == null || !(ReachUseCore.PlanKind((int)pr.mType) || (int)pr.mType == TendClipCore.kPortalLocked) || !BuSimOk(sim)) return null;
            IGameObject t = ia.Target;
            GameObject jig = ia is LeafPile.Rake ? CcJig(ia) : null;
            int ru = RuKindOf(ia);
            int kind = ChoreClipCore.Kind(BuIsSlotRoute(r), jig != null && CcSlotOf(r, jig), ru == ReachUseCore.kFire, ru == ReachUseCore.kFloor,
                ru == ReachUseCore.kSmall, ru == ReachUseCore.kPlant, ia is ToyBoxToy.PutAway, t is FirePit);
            if (kind == ChoreClipCore.kNone) return null;
            bool terrain = t is Terrain;
            Vector3 goal = r.GetApproximateOriginalDestination();
            Vector3 at;
            if (kind == ChoreClipCore.kRake)
            {
                if (!BuValid(goal) || BuFlat(goal, jig.Position) > kRuGoalSlack) goal = jig.Position;
                at = goal;
            }
            else
            {
                if (!BuValid(goal) && !terrain && t != null) goal = t.Position;
                bool known = BuValid(goal);
                if (!ReachUseCore.GoalAtTarget(terrain, known, known && !terrain && t != null ? BuFlat(goal, t.Position) : 0f, kRuGoalSlack)) return null;
                at = terrain || t == null ? goal : t.Position;
            }
            Lot lot = LotManager.GetLotAtPoint(at);
            if (lot == null || lot.IsWorldLot || sim.LotCurrent != lot) return null;
            List<GameObject> doors;
            string lockWhy;
            LotLocation loc = LotLocation.Invalid;
            World.GetLotLocation(at, ref loc);
            int k18 = CcPortalLock(sim, pr, lot, loc.mRoom, out doors, out lockWhy);
            if (!ChoreClipCore.PlanKind((int)pr.mType, k18))
            {
                CcLine(BuWho(sim) + " " + sim.FullName + ", " + ia.GetType().Name + ": PortalLocked kept as EA's (" + lockWhy + ")");
                return null;
            }
            int[] c = PatchCounters();
            int d = ChoreClipCore.Scope(true, sim.IsHuman, IsPlayerSim(sim), ShortcutOn("choreclip"), ShortcutOn("chorecliphh"));
            if (d == HhSharedCore.kWould) { c[kCcWould]++; return null; }
            if (d != HhSharedCore.kGo) { c[kCcExempt]++; return null; }
            long last;
            if (sCcCool.TryGetValue(CcCoolKey(sim, at), out last) && BlockedUseCore.Cooling(SimClock.CurrentTicks, last, SimClock.ConvertToTicks(kCcCoolMinutes, TimeUnit.Minutes)))
            { c[kCcCooling]++; return null; }
            c[kCcCases]++;
            CcCase q = new CcCase();
            q.Kind = kind; q.At = at; q.Lot = lot; q.Target = t as GameObject; q.Jig = jig; q.Saved = pr; q.Doors = doors; q.LaneEnd = k18 == TendClipCore.kLaneEnd;
            q.Head = BuWho(sim) + " " + sim.FullName + ", " + ia.GetType().Name + " -> " + (t != null ? t.GetType().Name : "?") + " at " + BuAt(at)
                + " (" + ChoreClipCore.Name(kind) + ", " + pr.mType + (k18 == TendClipCore.kLaneEnd ? " lane end: " + lockWhy : "") + ", blocker 0x" + pr.mBlockerObjectId.ToString("X") + (afterWalk ? ", after a walk" : "") + ")";
            return q;
        }

        // The engine for a choreclip case. kGrace / kClip: r holds the plan to walk; kKeep: r as it was, the case cools down.
        static int CcStep(Sim sim, Route r, CcCase q)
        {
            GameObject target = q.Target, jig = q.Jig;
            Vector3 end;
            string why;
            int step = CcPlan(sim, r, q.Saved, q.At, q.Lot, delegate(GameObject o) { return o == target || o == jig || o is Terrain; },
                kCcNear, ChoreClipCore.EndMax(q.Kind), q.Ignored, q.Doors, q.LaneEnd, out end, out why);
            int[] c = PatchCounters();
            if (step == TendClipCore.kGrace) { c[kCcGrace]++; CcLine(q.Head + ": open after the grace, walks"); }
            else if (step == TendClipCore.kClip)
            {
                c[kCcClip]++;
                c[CcKindCounter(q.Kind)]++;
                CcLine(q.Head + ": walks through " + q.Ignored.Count + " object(s) to " + BuAt(end) + " (" + why + ")");
            }
            else
            {
                c[kCcKept]++;
                if (sCcCool.Count >= kCcMaxCool) sCcCool.Clear();
                sCcCool[CcCoolKey(sim, q.At)] = SimClock.CurrentTicks;
                CcLine(q.Head + ": kept, " + why);
            }
            return step;
        }

        static void CcError(Route r, CcCase q)
        {
            PatchCounters()[kCcErrors]++;
            try
            {
                if (q == null) return;
                CcUnignore(r, q.Ignored);
                r.PlanResult = q.Saved;
            }
            catch (ResetException) { throw; }
            catch (Exception) { }  // the error is counted above; this only restores the plan
        }

        // repros choreclip-trash-check / choreclip-puddle-check: "run" the rules with controls (no game state), "result" the counters
        // and the last line; result also logs "choreclip result (switch on|off): would 8664=n, fixed 8662=n, errors 8667=n, ..."
        public static string ChoreClipCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                // one log line for the queue (logRequire reads ts3native.log): fixed = clip walks; grace walks and the rest follow
                string line = "choreclip result (switch " + (ShortcutOn("choreclip") ? "on" : "off") + "): would " + kCcWould + "=" + c[kCcWould]
                    + ", fixed " + kCcClip + "=" + c[kCcClip] + ", errors " + kCcErrors + "=" + c[kCcErrors] + ", grace " + kCcGrace + "=" + c[kCcGrace]
                    + ", kept " + kCcKept + "=" + c[kCcKept] + ", cases " + kCcCases + "=" + c[kCcCases] + ", exempt " + kCcExempt + "=" + c[kCcExempt]
                    + ", stopped " + kCcStopped + "=" + c[kCcStopped] + ", cooling " + kCcCooling + "=" + c[kCcCooling] + ", floor " + kCcFloor + "=" + c[kCcFloor]
                    + ", small " + kCcSmall + "=" + c[kCcSmall] + ", rake " + kCcRake + "=" + c[kCcRake] + ", firepit " + kCcFirePit + "=" + c[kCcFirePit]
                    + "; installed=" + Instantiator.kChoreClip + " hh=" + (ShortcutOn("chorecliphh") ? "on" : "off");
                DiagLine(line);
                return line + "; last: " + sCcLast;
            }
            bool controls = ChoreClipCore.Kind(false, false, false, true, false, false, false, false) == ChoreClipCore.kFloor
                && ChoreClipCore.Kind(false, false, false, false, false, false, true, false) == ChoreClipCore.kSmall
                && ChoreClipCore.Kind(true, true, false, false, false, false, false, false) == ChoreClipCore.kRake
                && ChoreClipCore.Kind(true, false, false, false, true, false, false, false) == ChoreClipCore.kNone
                && ChoreClipCore.Kind(false, false, false, false, false, true, false, false) == ChoreClipCore.kNone
                && ChoreClipCore.Kind(false, false, true, false, false, false, false, true) == ChoreClipCore.kNone
                && ChoreClipCore.Scope(true, true, true, false, true) == HhSharedCore.kWould && ChoreClipCore.Scope(true, true, true, true, false) == HhSharedCore.kExempt
                && ChoreClipCore.EndOk(1f, 0f, false, false, 1.6f) && !ChoreClipCore.EndOk(1f, 0f, false, false, 0.5f) && !ChoreClipCore.EndOk(1f, 0f, true, false, 1.6f)
                && ChoreClipCore.PlanKind(18, TendClipCore.PortalLock(18, false, 0)) && !ChoreClipCore.PlanKind(18, TendClipCore.PortalLock(18, true, 0))
                && !ChoreClipCore.PlanKind(18, TendClipCore.PortalLock(18, false, 1))
                && TendClipCore.GoalStepFailure(18) && TendClipCore.GoalStepFailure(10) && !TendClipCore.GoalStepFailure(16);
            int d = ChoreClipCore.Scope(true, true, true, ShortcutOn("choreclip"), ShortcutOn("chorecliphh"));
            return "choreclip check: controls ok=" + controls + ", installed=" + Instantiator.kChoreClip + ", household decision " + d
                + ", verdict: " + (controls && Instantiator.kChoreClip && d == HhSharedCore.kGo ? "FIXED" : "BROKEN");
        }
    }
}
