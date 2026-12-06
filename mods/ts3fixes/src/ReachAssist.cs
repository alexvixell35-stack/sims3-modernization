using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // ReachAssist (docs/626): the one mechanism for a task whose spot objects close. One grace, one order of steps, one
    // scope test, one lock test, one set of counters; per task a ReachPolicy (ReachAssistCore.cs: the order, the table).
    // Entry: ReachAssist.TryResolve (plans, never walks) + ReachAssist.Finish (after the caller's walk). Callers:
    //   reachuse2 / reachuse2hh (this file): a player's wish (2026-12-06), "more of these tasks that get Sims stuck" done
    //     through the objects in the way, as reachuse's clean-up already is. Point routes: RouteReach2 in blockeduse's DoRoute
    //     hook (BlockedUse.cs). Slot routes: blockeduse's own steps (walk up, clip, snap) with this order and limits: the
    //     grace first, the snap at most kSnapSlot (BuCase.Assist).
    //   fireclip (its own branch): Fire.PlanRouteToExtinguish's failed plan, policy kTaskFire.
    //   reachmore / reachmorehh (docs/624): rings round a Sim, point routes through RouteReach2 as reachuse2's: a guest's
    //     cheer at a birthday (ParticipateInBirthdayCelebration, 2-3.5 m from the celebrant in the celebrant's room) and a
    //     scare (Sim+BaseScare: 1-2.5 m behind the target in its room, then EA's own RouteToDynamicObjectRadius). Policies
    //     kTaskCheer / kTaskScare: the grace, the goal repair, the clip walk (never ending on a Sim), the near spot without
    //     EA's room and angle limits (cheer one tile farther), never a snap. A Sim as blocker keeps the game's answer.
    //
    // [verified, route-failure logs: tools/static/route-reach + the routefail lines of 1,676 distinct ts3native logs] After
    // the chores reachuse and blockeduse cover, the household tasks whose walk fails most often (no Sim as blocker, a locked
    // door not counted) go to another object than their target: the fridge (Fridge_EatLeftovers 1,155, Fridge_Have 1,101,
    // Fridge_CleanOutBadFood 72), a plate on a counter (ServingContainerGroup_GrabAServing 1,145), the sink, dishwasher or
    // can with the dishes in hand (ServingContainer_CleanUp 762, PutAwayLeftovers 539), the dishwasher (UseDishwasher 574), a
    // surface or the bookshelf with a thing in hand (PutDownHeldObject 550, Book_PutAway 503), the stove and counter
    // (Pot_CookOnStove 226, FoodTray_Prepare 142, Cuttingboard_CleanUp 101).
    // [verified, decompiled] Fridge.RouteToOpen (and FutureFoodSynthesizer.RouteToOpen, its copy) plans the walk to the
    // fridge's slot and answers a failed plan itself (balloon, false) BEFORE DoRoute, so no DoRoute rule ever sees a closed
    // fridge; fridgeshare's FrsRouteSlot (FridgeShare.cs) copied that early answer. With reachuse2 on (and the Sim in scope)
    // the failed plan goes on to DoRoute (RaWalk); a case the steps keep gets the game's early answer back.
    //
    // Never: a Sim as target (except a SimRing policy, which only walks to a ring round it), a locked door (no plan passes walls or portals the planner refuses), a snap into a room the
    // player locked against the Sim, across a wall, to another level or lot. The Sim keeps its object and its order: nothing
    // is redirected. Humans only. Off = compare mode: counted, nothing done. reachuse2log writes one line per act. A kept case
    // cools down kRaCooldownMinutes. Counters 8000-8019. Check: ReachUse2Check.
    public static partial class Fixes
    {
        const int kRaCases = 8000, kRaWould = 8001, kRaExempt = 8002, kRaGrace = 8003, kRaRepair = 8004, kRaClip = 8005, kRaNear = 8006,
            kRaSnap = 8007, kRaSnapUnseen = 8008, kRaKept = 8009, kRaCooling = 8010, kRaStopped = 8011, kRaHandOver = 8012, kRaHandKept = 8013,
            kRaErrors = 8014, kRaFire = 8015, kRaFood = 8016, kRaKitchen = 8017, kRaCarry = 8018, kRaSlot = 8019;
        // reachmore (docs/624): 8020-8039 reserved; cases per ring task, of them with a Sim as blocker (the game's answer)
        const int kRaCheer = 8020, kRaScare = 8021, kRaRingSim = 8022;
        const float kRaCooldownMinutes = 30f;
        const int kRaMaxCool = 256;

        public sealed class ReachResult
        {
            public int Step;
            public Route Walk;
            public Vector3 At = Vector3.Invalid;
            public string Why = "";
            public bool Tried;  // the case was in scope and the steps ran (kKeep with Tried: the game's answer, and it cools down)
            internal Vector3 Goal; internal ulong LotId; internal ReachPolicy Policy; internal string Head = "";
            internal bool OptSet, OptObjects, OptOverride, OptChecks, OptNear;
            internal string NearWhy = "";
            internal Vector3 DoorAt = Vector3.Invalid, DoorOut = Vector3.Invalid;  // the near spot's door opening (RaNearRing): centre, outward normal
            internal float DoorHalf = ReachAssistCore.kDoorHalf;  // and its half width
        }

        static readonly Dictionary<ulong, long> sRaCool = new Dictionary<ulong, long>();
        static readonly LineCapCore sRaCap = new LineCapCore(20, 60000, 300);
        static readonly string[] kRaSites = { "resolve", "finish", "hand over", "slot", "route" };
        static readonly int[] sRaSiteErrors = new int[5];
        static string sRaLast = "", sRaLastError = "", sRaMissing = "";
        static float sRaFridgeWait = 15f, sRaSynthWait = 15f;

        // Tuning-gated (ApplyTuned): the RouteToOpen hand-over goes in only with reachuse2 on at load. The DoRoute steps ride
        // blockeduse's hook and count in compare mode either way.
        static void ApplyReachUse2()
        {
            if (!ShortcutOn("reachuse2")) return;
            const BindingFlags st = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            FieldInfo f = typeof(Fridge).GetField("kTimeToWaitInLine", st), s = typeof(FutureFoodSynthesizer).GetField("kTimeToWaitInLine", st);
            if (f != null) sRaFridgeWait = (float)f.GetValue(null);
            if (s != null) sRaSynthWait = (float)s.GetValue(null);
            sRaMissing = "";
            bool fridge = Patch(typeof(Fridge), "RouteToOpen", new Type[] { typeof(InteractionInstance), typeof(bool) }, typeof(RaFridgeHook), "OpenHook", "OpenOrig");
            bool synth = Patch(typeof(FutureFoodSynthesizer), "RouteToOpen", new Type[] { typeof(InteractionInstance), typeof(bool) }, typeof(RaSynthHook), "OpenHook", "OpenOrig");
            if (!fridge) sRaMissing += "Fridge.RouteToOpen ";
            if (!synth) sRaMissing += "FutureFoodSynthesizer.RouteToOpen";
            sRaMissing = sRaMissing.Trim();
            TunedLog("kReachUse2", fridge, "reachuse2 Fridge.RouteToOpen hand-over");
            TunedLog("kReachUse2", synth, "reachuse2 FutureFoodSynthesizer.RouteToOpen hand-over");
        }

        static void RaError(int site, Exception e)
        {
            PatchCounters()[kRaErrors]++;
            sRaLastError = "reachassist: error at " + kRaSites[site] + ": " + e.GetType().Name + ": " + e.Message;
            if (sRaSiteErrors[site]++ < 3) DiagLine(sRaLastError);
        }

        static void RaLine(string text)
        {
            sRaLast = text;
            if (ShortcutOn("reachuse2log") && sRaCap.Take(System.Environment.TickCount)) DiagLine("reachassist: " + text);
        }

        static int RaScope(Sim sim, ReachPolicy p)
        {
            return ReachAssistCore.Scope(sim.IsHuman, IsPlayerSim(sim), p.Switch != null && ShortcutOn(p.Switch), p.HhSwitch != null && ShortcutOn(p.HhSwitch));
        }

        static void RaCountTask(int task)
        {
            int[] c = PatchCounters();
            switch (task)
            {
                case ReachAssistCore.kTaskFire: c[kRaFire]++; break;
                case ReachAssistCore.kTaskFood: c[kRaFood]++; break;
                case ReachAssistCore.kTaskKitchen: c[kRaKitchen]++; break;
                case ReachAssistCore.kTaskCarry: c[kRaCarry]++; break;
                case ReachAssistCore.kTaskCheer: c[kRaCheer]++; break;
                case ReachAssistCore.kTaskScare: c[kRaScare]++; break;
            }
        }

        static string RaTaskName(int task)
        {
            return task == ReachAssistCore.kTaskFire ? "fire" : task == ReachAssistCore.kTaskFood ? "food" : task == ReachAssistCore.kTaskKitchen ? "kitchen"
                : task == ReachAssistCore.kTaskCarry ? "carry" : task == ReachAssistCore.kTaskCheer ? "cheer" : task == ReachAssistCore.kTaskScare ? "scare" : "other";
        }

        static string RaStepName(int step)
        {
            switch (step)
            {
                case ReachAssistCore.kGrace: return "walk after the grace";
                case ReachAssistCore.kRepair: return "goal repaired";
                case ReachAssistCore.kClip: return "clip walk";
                case ReachAssistCore.kNear: return "near spot";
                case ReachAssistCore.kSnap: return "snap";
                default: return "kept";
            }
        }

        static ulong RaCoolKey(Sim sim, Vector3 goal) { return RuCoolKey(sim, goal) * 31UL; }

        static bool RaCooling(Sim sim, Vector3 goal)
        {
            long last;
            return sRaCool.TryGetValue(RaCoolKey(sim, goal), out last)
                && BlockedUseCore.Cooling(SimClock.CurrentTicks, last, SimClock.ConvertToTicks(kRaCooldownMinutes, TimeUnit.Minutes));
        }

        static void RaCoolSet(Sim sim, Vector3 goal)
        {
            if (sRaCool.Count >= kRaMaxCool) sRaCool.Clear();
            sRaCool[RaCoolKey(sim, goal)] = SimClock.CurrentTicks;
        }

        // The grace: the Sim stands HhGraceMs, then r is planned again as the game planned it. True = it succeeded.
        static bool RaGraceWait(Sim sim, Route r, RoutePlanResult saved)
        {
            int t0 = System.Environment.TickCount, ms = HhGraceMs();
            for (int i = 0; i < 2000 && System.Environment.TickCount - t0 < ms; i++)
            {
                Simulator.Sleep(10);
                if (sim.HasBeenDestroyed || sim.HasExitReason()) { r.PlanResult = saved; return false; }
            }
            if (r.Plan().Succeeded()) return true;
            r.PlanResult = saved;
            return false;
        }

        static void RaSaveOptions(Route r, ReachResult res)
        {
            res.OptObjects = r.GetOption(Route.RouteOption.PassThroughObjects);
            res.OptOverride = r.GetOption(Route.RouteOption.UserOverrideSlotObstruction);
            res.OptChecks = r.GetOption(Route.RouteOption.DoSlotObstructionChecksUserOverride);
            res.OptNear = r.GetOption(Route.RouteOption.CheckForFootprintsNearGoals);
            res.OptSet = true;
        }

        static void RaRestore(Route r, ReachResult res)
        {
            if (r == null || !res.OptSet) return;
            r.SetOption(Route.RouteOption.PassThroughObjects, res.OptObjects);
            r.SetOption(Route.RouteOption.UserOverrideSlotObstruction, res.OptOverride);
            r.SetOption(Route.RouteOption.DoSlotObstructionChecksUserOverride, res.OptChecks);
            r.SetOption(Route.RouteOption.CheckForFootprintsNearGoals, res.OptNear);
            res.OptSet = false;
        }

        static int RaStand(Vector3 at, ReachResult q, float reach)
        {
            float flat = BuFlat(at, q.Goal), dy = at.y - q.Goal.y;
            int st = ReachUseCore.Stand(flat, dy, false, reach, ReachAssistCore.kMaxDy);
            return st != ReachUseCore.kStandOk ? st : ReachUseCore.Stand(flat, dy, RaWall(q.LotId, at, q.Goal, q.DoorAt, q.DoorOut, q.DoorHalf), reach, ReachAssistCore.kMaxDy);
        }

        // A wall between `at` and the goal. door = the opening of a door of the goal's room (Vector3.Invalid: none), outward
        // = its normal away from the goal, half = its half width: then no ray crosses the door (the wall test counts the
        // door as a wall); the straight line must pass through the opening and the legs that stop short of it be clear
        // (ReachAssistCore.DoorCross).
        static bool RaWall(ulong lotId, Vector3 at, Vector3 goal, Vector3 door, Vector3 outward, float half)
        {
            if (!RuWall(lotId, at, goal)) return false;
            if (!BuValid(door)) return true;
            float[] l = new float[8];
            if (ReachAssistCore.DoorCross(goal.x, goal.z, at.x, at.z, door.x, door.z, outward.x, outward.z, half, l) != ReachAssistCore.kDoorOk) return true;
            return RaLegWall(lotId, l, goal.y, at.y);
        }

        // A wall on either short leg of ReachAssistCore.DoorCross (an empty leg: none).
        static bool RaLegWall(ulong lotId, float[] l, float goalY, float atY)
        {
            return (l[0] != l[2] || l[1] != l[3]) && RuWall(lotId, new Vector3(l[0], goalY, l[1]), new Vector3(l[2], goalY, l[3]))
                || (l[4] != l[6] || l[5] != l[7]) && RuWall(lotId, new Vector3(l[4], atY, l[5]), new Vector3(l[6], atY, l[7]));
        }

        // A door's opening: centre on the wall line, normal away from g, half width. From the door's routing slots (front
        // slot i and rear slot i face each other across the wall line, one lane each); without them the bounding-box
        // centre and ReachAssistCore.DoorOut (s2416: the door's Position is not the opening centre, it lay 1.1 m from a
        // Sim in a 1x1 closet).
        static bool RaDoorOpening(CommonDoor dr, Vector3 g, out Vector3 c, out Vector3 n, out float half)
        {
            c = Vector3.Invalid; n = Vector3.Invalid; half = ReachAssistCore.kDoorHalf;
            List<Vector3> mids = new List<Vector3>();
            Vector3 dir = Vector3.Zero;
            try
            {
                List<Slot> fs = dr.GetRoutingSlotsOnSide(CommonDoor.tSide.Front), bs = dr.GetRoutingSlotsOnSide(CommonDoor.tSide.Back);
                for (int i = 0; fs != null && bs != null && i < fs.Count && i < bs.Count; i++)
                {
                    Vector3 a = dr.GetPositionOfSlot(fs[i]), b = dr.GetPositionOfSlot(bs[i]);
                    if (!BuValid(a) || !BuValid(b) || BuFlat(a, b) < 0.1f) { mids.Clear(); break; }
                    mids.Add((a + b) * 0.5f);
                    dir = dir + (b - a);
                }
            }
            catch (Exception) { mids.Clear(); }
            float nx, nz;
            if (mids.Count > 0)
            {
                Vector3 sum = Vector3.Zero;
                foreach (Vector3 m in mids) sum = sum + m;
                c = sum * (1f / mids.Count);
                float l = (float)Math.Sqrt(dir.x * dir.x + dir.z * dir.z);
                if (l < 0.001f) return false;
                nx = dir.x / l; nz = dir.z / l;
                if (nx * (c.x - g.x) + nz * (c.z - g.z) < 0f) { nx = -nx; nz = -nz; }
                foreach (Vector3 m in mids)
                {
                    float lat = Math.Abs((m.x - c.x) * -nz + (m.z - c.z) * nx);
                    if (lat + ReachAssistCore.kDoorHalf > half) half = lat + ReachAssistCore.kDoorHalf;
                }
            }
            else
            {
                c = dr.CauseEffectTargetPosition;
                if (!BuValid(c)) return false;
                Vector3 fw = dr.ForwardVector;
                float[] o = ReachAssistCore.DoorOut(fw.x, fw.z, c.x - g.x, c.z - g.z);
                if (o == null) return false;
                nx = o[0]; nz = o[1];
            }
            n = new Vector3(nx, 0f, nz);
            return true;
        }

        static void RaAnswer(Route r, Vector3 at)
        {
            if (r == null) return;
            RoutePlanResult ok = new RoutePlanResult();
            ok.mType = RoutePlanResultType.Succeeded;
            ok.mDestination = at;
            r.PlanResult = ok;
        }

        static ReachResult RaKeep(Sim sim, ReachResult res, string why)
        {
            res.Step = ReachAssistCore.kKeep; res.Walk = null; res.Why = why;
            PatchCounters()[kRaKept]++;
            RaCoolSet(sim, res.Goal);
            RaLine(res.Head + ": kept, " + why);
            return res;
        }

        // The steps of one failed plan (ReachAssistCore order). Plans only; the grace sleeps. failed keeps its plan result
        // and options unless the step re-planned it (kGrace, kRepair, kClip: walk failed itself).
        static ReachResult RaResolve(ReachResult res, Sim sim, Route failed, InteractionInstance ia, IGameObject target, Vector3 goal, ReachPolicy p)
        {
            res.Policy = p;
            if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || failed == null || p == null) { res.Why = "no Sim or route"; return res; }
            RoutePlanResult saved = failed.PlanResult;
            if (!BuValid(goal) && p.SimRing && target != null) goal = p.Task == ReachAssistCore.kTaskCheer && target.Parent != null ? target.Parent.Position : target.Position;  // the ring's centre, as EA plans it
            if (!BuValid(goal)) goal = failed.GetApproximateOriginalDestination();
            if (!BuValid(goal) && target != null) goal = target.Position;
            res.Goal = goal;
            res.Head = BuWho(sim) + " " + sim.FullName + ", " + (ia != null ? ia.GetType().Name : "?") + " -> " + (target != null ? target.GetType().Name : "?") + " at "
                + BuAt(goal) + " (" + RaTaskName(p.Task) + ", " + saved.mType + ")";
            bool blockerSim = saved.mBlockerType == RouteBlockerType.Sim || (saved.mBlockerObjectId != 0 && GameObject.GetObject(new ObjectGuid(saved.mBlockerObjectId)) is Sim);
            if (p.SimRing && blockerSim && ReachAssistCore.PlanKind((int)saved.mType, false)) PatchCounters()[kRaRingSim]++;
            if (!BuValid(goal) || (target is Sim && !p.SimRing) || !BuSimOk(sim) || !ReachAssistCore.PlanKind((int)saved.mType, blockerSim)) { res.Why = "not a closed spot"; return res; }
            int[] c = PatchCounters();
            c[kRaCases]++;
            RaCountTask(p.Task);
            int d = RaScope(sim, p);
            if (d == HhSharedCore.kWould) { c[kRaWould]++; res.Why = "off"; return res; }
            if (d != HhSharedCore.kGo) { c[kRaExempt]++; res.Why = "out of scope"; return res; }
            if (RaCooling(sim, goal)) { c[kRaCooling]++; res.Why = "cooling down"; return res; }
            res.Tried = true;
            Lot lot = LotManager.GetLotAtPoint(goal);
            if (lot == null || lot.IsWorldLot || sim.LotCurrent != lot) return RaKeep(sim, res, "the goal is on the world lot or another lot");
            res.LotId = lot.LotId;

            // 1. the grace
            if (p.Grace && RaGraceWait(sim, failed, saved)) return RaGo(res, ReachAssistCore.kGrace, failed, c);
            // 2. the goal repair: slot obstruction and footprints near the goal ignored, a normal walk
            RaSaveOptions(failed, res);
            failed.SetOption(Route.RouteOption.UserOverrideSlotObstruction, true);
            failed.SetOption(Route.RouteOption.DoSlotObstructionChecksUserOverride, false);
            failed.SetOption(Route.RouteOption.CheckForFootprintsNearGoals, false);
            RoutePlanResult pr = failed.Plan();
            if (ReachAssistCore.Step(p, false, pr.Succeeded(), false, 0f, false, false, false) == ReachAssistCore.kRepair) return RaGo(res, ReachAssistCore.kRepair, failed, c);
            // 3. the clip walk
            if (p.ClipWalk)
            {
                failed.SetOption(Route.RouteOption.PassThroughObjects, true);
                pr = failed.Plan();
                bool ok = pr.Succeeded();
                float len = ok ? (pr.mDistanceTotal > 0f ? pr.mDistanceTotal : failed.GetRouteLength()) : 0f;
                if (ReachAssistCore.Step(p, false, false, ok, len, ok && BuSimAt(pr.mDestination, sim, sim.LotCurrent), false, false) == ReachAssistCore.kClip)
                {
                    res.At = pr.mDestination;
                    return RaGo(res, ReachAssistCore.kClip, failed, c);
                }
            }
            RaRestore(failed, res);
            failed.PlanResult = saved;
            // 4. the near spot
            int stand;
            Route near = p.Reach > 0f ? RuNearPlan(sim, goal, p.MinDist, p.Reach, res.LotId, failed.ExecutionFromNonSimTaskIsSafe, RouteOrientationPreference.TowardsObject,
                delegate(Vector3 at) { return RaStand(at, res, p.Reach); }, out stand) : null;
            if (near == null && p.Reach > 0f) near = RaNearRing(sim, res, p, failed.ExecutionFromNonSimTaskIsSafe);
            if (near != null)
            {
                res.At = near.PlanResult.mDestination;
                return RaGo(res, ReachAssistCore.kNear, near, c);
            }
            // 5. the faded snap
            Vector3 from = sim.Position;
            LotLocation loc = default(LotLocation);
            World.GetLotLocationAtFloor(goal, ref loc);
            bool locked = loc.mRoom != sim.RoomId && HhDoorLockedAgainst(sim, sim.LotCurrent, loc.mRoom);
            bool snapOk = ReachAssistCore.SnapOk(true, BuFlat(from, goal), goal.y - from.y, p.SnapMax, RuWall(res.LotId, from, goal), locked, BuSimAt(goal, sim, sim.LotCurrent));
            if (ReachAssistCore.Step(p, false, false, false, 0f, false, false, snapOk) == ReachAssistCore.kSnap)
            {
                res.Step = ReachAssistCore.kSnap; res.At = goal; res.Why = "snap " + BuFlat(from, goal).ToString("0.0") + " m";
                return res;  // counted in Finish, where it is done
            }
            return RaKeep(sim, res, "no repaired goal, no clip walk, no near spot within " + p.Reach.ToString("0.0") + " m, no snap (" + BuFlat(from, goal).ToString("0.0") + " m"
                + (locked ? ", a locked room" : "") + (res.NearWhy.Length > 0 ? "; " + res.NearWhy : "") + ")");
        }

        // Step 4, second try: places on rings round the goal (ReachAssistCore.NearRadii / NearPlaceOk), nearest to the Sim
        // first; the first normal plan to one of them that ends there wins. Reaches the doorway of a small room whose ring
        // lies behind its walls (a Sim in a closet), never through a wall or into a room locked against the Sim.
        static Route RaNearRing(Sim sim, ReachResult res, ReachPolicy p, bool safeFromNonSimTask)
        {
            Vector3 g = res.Goal;
            int goalRoom = World.GetRoomId(g);
            Lot lot = sim.LotCurrent;
            bool locked = goalRoom != sim.RoomId && HhDoorLockedAgainst(sim, lot, goalRoom);
            List<Vector3> at = new List<Vector3>();
            int wall = 0, lockedOut = 0, other = 0, failed = 0;
            foreach (float rad in ReachAssistCore.NearRadii(p.MinDist, p.Reach))
                for (int k = 0; k < ReachAssistCore.kNearAngles; k++)
                {
                    double ang = k * 2.0 * Math.PI / ReachAssistCore.kNearAngles;
                    Vector3 v = new Vector3(g.x + rad * (float)Math.Cos(ang), g.y, g.z + rad * (float)Math.Sin(ang));
                    if (LotManager.GetLotAtPoint(v) != lot) continue;
                    bool w = RuWall(res.LotId, v, g), o = World.GetRoomId(v) != goalRoom;
                    if (!ReachAssistCore.NearPlaceOk(BuFlat(v, g), 0f, p.MinDist, p.Reach, w, o, locked)) { if (w) wall++; else if (o && locked) lockedOut++; else other++; continue; }
                    at.Add(v);
                }
            // the doorways of the goal's room and the tiles just outside them (a door locked against the Sim: logged "locked", never taken)
            List<Vector3> doorOf = new List<Vector3>(), outOf = new List<Vector3>();
            List<float> halfOf = new List<float>();
            int doors = 0;
            string doorWhy = "";
            foreach (CommonDoor dr in lot.GetObjects<CommonDoor>())
            {
                if (dr == null || dr.HasBeenDestroyed) continue;
                int[] rc = dr.GetRoomConnections();
                if (rc == null || rc.Length < 2 || (rc[0] != goalRoom && rc[1] != goalRoom)) continue;
                bool doorLocked = dr.LockType != CommonDoor.tLock.Anybody && !dr.IsAllowedThrough(sim);
                if (doorLocked) lockedOut++;
                Vector3 c, f;
                float half;
                if (!RaDoorOpening(dr, g, out c, out f, out half)) continue;
                doors++;
                doorWhy += (doorWhy.Length > 0 ? "; " : "") + "opening " + (c.x - g.x).ToString("0.00") + "," + (c.z - g.z).ToString("0.00")
                    + " out " + f.x.ToString("0.0") + "," + f.z.ToString("0.0") + " half " + half.ToString("0.0") + ":";
                foreach (float t in ReachAssistCore.kDoorSteps)
                {
                    Vector3 v = c + f * t;
                    v.y = g.y;
                    float[] l = new float[8];
                    int cross = ReachAssistCore.DoorCross(g.x, g.z, v.x, v.z, c.x, c.z, f.x, f.z, half, l);
                    int rv = World.GetRoomId(v);
                    bool roomOk = t < ReachAssistCore.kDoorOnLine || rv != goalRoom && (rv == rc[0] || rv == rc[1]);
                    int why = ReachAssistCore.DoorPlace(BuFlat(v, g), 0f, p.MinDist, p.Reach, cross, roomOk, doorLocked,
                        cross == ReachAssistCore.kDoorOk && RaLegWall(res.LotId, l, g.y, v.y));
                    doorWhy += " " + t.ToString("0.0") + " m " + ReachAssistCore.DoorWhy(why) + " " + BuFlat(v, g).ToString("0.0");
                    if (why != ReachAssistCore.kDoorOk) continue;
                    at.Insert(0, v); doorOf.Insert(0, c); outOf.Insert(0, f); halfOf.Insert(0, half);
                }
            }
            Vector3 from = sim.Position;
            int nDoor = doorOf.Count;
            // door places first (nearest to the Sim first among them), then the ring places
            List<Vector3> ring = at.GetRange(nDoor, at.Count - nDoor);
            ring.Sort(delegate(Vector3 x, Vector3 y) { return BuFlat(x, from).CompareTo(BuFlat(y, from)); });
            at.RemoveRange(nDoor, at.Count - nDoor);
            at.AddRange(ring);
            for (int i = 0; i < at.Count && i < ReachAssistCore.kNearTries + nDoor; i++)
            {
                Vector3 dAt = i < nDoor ? doorOf[i] : Vector3.Invalid, dOut = i < nDoor ? outOf[i] : Vector3.Invalid;
                float dHalf = i < nDoor ? halfOf[i] : ReachAssistCore.kDoorHalf;
                Route r = sim.CreateRoute();
                r.DoRouteFail = false;
                r.ExecutionFromNonSimTaskIsSafe = safeFromNonSimTask;
                RoutePlanResult pr = r.PlanToPointRadialRange(at[i], 0f, 0.3f, RouteDistancePreference.PreferNearestToRouteDestination, RouteOrientationPreference.TowardsObject, res.LotId, null);
                if (!pr.Succeeded() || !BuValid(pr.mDestination)) { failed++; continue; }
                Vector3 d = pr.mDestination;
                if (!ReachAssistCore.NearPlaceOk(BuFlat(d, g), d.y - g.y, p.MinDist, p.Reach, RaWall(res.LotId, d, g, dAt, dOut, dHalf), World.GetRoomId(d) != goalRoom && !BuValid(dAt), locked)) { failed++; continue; }
                res.DoorAt = dAt; res.DoorOut = dOut; res.DoorHalf = dHalf;
                return r;
            }
            res.NearWhy = "places " + at.Count + " (doorway places " + nDoor + " at " + doors + " open doors [" + doorWhy + "]; ring places behind a wall " + wall + ", locked room " + lockedOut + ", other lot or reach " + other + "), plans failed " + failed;
            return null;
        }

        static ReachResult RaGo(ReachResult res, int step, Route walk, int[] c)
        {
            res.Step = step; res.Walk = walk; res.Why = RaStepName(step);
            c[step == ReachAssistCore.kGrace ? kRaGrace : step == ReachAssistCore.kRepair ? kRaRepair : step == ReachAssistCore.kClip ? kRaClip : kRaNear]++;
            RaLine(res.Head + ": " + res.Why + (BuValid(res.At) ? " to " + BuAt(res.At) : ""));
            return res;
        }

        // After the walk (or at once for a snap). True = the task goes on: failed (when given) answers "arrived".
        static bool RaFinish(Sim sim, Route failed, ReachResult res, bool walked)
        {
            int[] c = PatchCounters();
            RaRestore(failed, res);
            if (res.Step == ReachAssistCore.kKeep || sim == null || sim.HasBeenDestroyed) return false;
            if (res.Step == ReachAssistCore.kSnap)
            {
                Vector3 at = sim.Position, to = new Vector3(res.Goal.x - at.x, 0f, res.Goal.z - at.z);
                bool face = to.x * to.x + to.z * to.z > 0.0001f, fade = HhSnapSeen(sim, res.Goal);
                HhSnap(sim, res.Goal, face ? to.Normalize() : Vector3.Invalid, face, fade);
                c[fade ? kRaSnap : kRaSnapUnseen]++;
                RaAnswer(failed, res.Goal);
                RaLine(res.Head + ": " + res.Why + (fade ? ", faded" : ", unseen"));
                return true;
            }
            if (!walked) { c[kRaStopped]++; return false; }
            if (res.Step == ReachAssistCore.kNear)
            {
                if (RaStand(sim.Position, res, res.Policy.Reach + kRuArriveSlack) != ReachUseCore.kStandOk)
                {
                    c[kRaStopped]++;
                    RaCoolSet(sim, res.Goal);
                    RaLine(res.Head + ": kept, the near walk ended " + BuFlat(sim.Position, res.Goal).ToString("0.0") + " m away");
                    return false;
                }
                RuFace(sim, res.Goal);
                RaAnswer(failed, sim.Position);
            }
            return true;
        }

        // The public entry for every blocked-target fix (API: docs/626). See ReachAssistCore.cs for the order.
        public static class ReachAssist
        {
            // Plans only, never walks; with policy.Grace it waits the shared grace first (call from the Sim's own task).
            public static ReachResult TryResolve(Sim sim, Route failed, InteractionInstance ia, IGameObject target, Vector3 goal, ReachPolicy policy)
            {
                RoutePlanResult saved0 = failed != null ? failed.PlanResult : default(RoutePlanResult);
                ReachResult res = new ReachResult();
                try { return RaResolve(res, sim, failed, ia, target, goal, policy); }
                catch (ResetException) { throw; }
                catch (Exception e)
                {
                    RaError(0, e);
                    try { RaRestore(failed, res); if (failed != null) failed.PlanResult = saved0; } catch (Exception) { }  // the game's answer
                    res.Step = ReachAssistCore.kKeep; res.Walk = null; res.Why = "error";
                    return res;
                }
            }

            // After the caller walked res.Walk (walked = its answer; true for a snap or a plan handed back unwalked).
            public static bool Finish(Sim sim, Route failed, ReachResult res, bool walked)
            {
                try { return res != null && RaFinish(sim, failed, res, walked); }
                catch (ResetException) { throw; }
                catch (Exception e) { RaError(1, e); return false; }
            }

            public static bool Finish(Sim sim, Route failed, ReachResult res) { return Finish(sim, failed, res, true); }
        }

        // ---- reachuse2: the tasks, point routes (RouteReach2 in BlockedUse.cs) and slot routes (BuBegin) ----

        static int RaTaskOf(Sim sim, InteractionInstance ia, bool atTarget)
        {
            if (ia == null) return ReachAssistCore.kTaskOther;
            IGameObject t = ia.Target;
            return ReachAssistCore.Task(RuNames(ia.GetType()), t != null ? RuNames(t.GetType()) : "", t is Sim, sim.GetObjectInRightHand() != null, RuKindOf(ia), atTarget);
        }

        // A failed point plan in DoRoute: reachuse2's case? Null = not one (counts nothing).
        static ReachPolicy RaPointCase(Sim sim, Route r)
        {
            if (sim == null || sim.HasBeenDestroyed || BuIsSlotRoute(r)) return null;
            InteractionInstance ia = sim.CurrentInteraction;
            IGameObject t = ia != null ? ia.Target : null;
            Vector3 goal = r.GetApproximateOriginalDestination();
            if (t == null || !BuValid(goal)) return null;
            int task = RaTaskOf(sim, ia, t is Terrain || BuFlat(goal, t.Position) <= kRuGoalSlack);
            return task == ReachAssistCore.kTaskOther ? null : ReachAssistCore.Policy(task);
        }

        // A failed slot plan to obj (BuBegin): reachuse2's case in scope? Non-null = blockeduse's steps run with this policy's
        // grace and snap limit. Counts would / exempt / cooling.
        static ReachPolicy RaSlotCase(Sim sim, GameObject obj)
        {
            try
            {
                InteractionInstance ia = sim.CurrentInteraction;
                IGameObject t = ia != null ? ia.Target : null;
                bool own = t != null && (ReferenceEquals(t, obj) || ReferenceEquals(t.Parent, obj) || (t.Parent != null && ReferenceEquals(t.Parent.Parent, obj)));
                int task = RaTaskOf(sim, ia, own);
                if (task == ReachAssistCore.kTaskOther) return null;
                ReachPolicy p = ReachAssistCore.Policy(task);
                int[] c = PatchCounters();
                c[kRaCases]++;
                RaCountTask(task);
                int d = RaScope(sim, p);
                if (d == HhSharedCore.kWould) { c[kRaWould]++; return null; }
                if (d != HhSharedCore.kGo) { c[kRaExempt]++; return null; }
                if (RaCooling(sim, obj.Position)) { c[kRaCooling]++; return null; }
                c[kRaSlot]++;
                p.SnapMax = ReachAssistCore.kSnapSlot;
                RaLine(BuWho(sim) + " " + sim.FullName + ", " + ia.GetType().Name + " -> " + obj.GetType().Name + " 0x" + obj.ObjectId.Value.ToString("X") + " (" + RaTaskName(task) + ", slot): blockeduse's steps");
                return p;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { RaError(3, e); return null; }
        }

        // From BuApproach for an assisted slot case: the step's counters, the cooldown of a kept case.
        static void RaSlotStep(Sim sim, GameObject obj, int buStep, bool faded)
        {
            int[] c = PatchCounters();
            if (buStep == BlockedUseCore.kClip) c[kRaClip]++;
            else if (buStep == BlockedUseCore.kSnap) c[faded ? kRaSnap : kRaSnapUnseen]++;
            else { c[kRaKept]++; RaCoolSet(sim, obj.Position); }
        }

        // ---- the hand-over of a plan the game answers before DoRoute ----

        static bool RaHandOverFor(Sim a)
        {
            try { return a != null && !a.HasBeenDestroyed && a.SimDescription != null && RaScope(a, ReachAssistCore.Policy(ReachAssistCore.kTaskFood)) == HhSharedCore.kGo; }
            catch (ResetException) { throw; }
            catch (Exception e) { RaError(2, e); return false; }
        }

        // The walk of a planned route: a plan that succeeded is walked as the game walks it; a failed one goes to DoRoute so
        // its rules run, and a case they keep gets the game's early answer back. No catch round the walk.
        internal static bool RaWalk(Sim a, Route route, bool playRouteFail)
        {
            if (route.PlanResult.Succeeded())
            {
                route.DoRouteFail = playRouteFail;
                return a.DoRoute(route);
            }
            if (!ReachAssistCore.HandOver(true, RaHandOverFor(a) ? HhSharedCore.kGo : HhSharedCore.kNone))
            {
                if (playRouteFail) a.PlayRouteFailure();  // the game's early answer
                return false;
            }
            PatchCounters()[kRaHandOver]++;
            bool had = a.HasExitReason(ExitReason.RouteFailed);
            route.DoRouteFail = false;
            bool walked = a.DoRoute(route);
            if (ReachAssistCore.DropExitReason(walked, !route.PlanResult.Succeeded(), had))
            {
                PatchCounters()[kRaHandKept]++;
                a.RemoveExitReason(ExitReason.RouteFailed);
                if (playRouteFail) a.PlayRouteFailure();
            }
            return walked;
        }

        // `this` is the game's Fridge. EA's body; the only change is RaWalk instead of the early answer.
        public abstract class RaFridgeHook : Fridge
        {
            public bool OpenHook(InteractionInstance instance, bool playRouteFail)
            {
                Sim a = instance != null ? instance.InstanceActor : null;
                if (!RaHandOverFor(a)) return OpenOrig(instance, playRouteFail);
                if (!Line.WaitForTurn(instance, SimQueue.WaitBehavior.CutAheadOfLowerPrioritySims, ExitReason.Default, sRaFridgeWait)) return false;
                Route route = a.CreateRoute();
                route.PlanToSlot(this, Slot.RoutingSlot_0);
                return RaWalk(a, route, playRouteFail);
            }

            public bool OpenOrig(InteractionInstance instance, bool playRouteFail) { return false; }  // receives Fridge.RouteToOpen's original body
        }

        // `this` is the game's FutureFoodSynthesizer (its RouteToOpen is a copy of the fridge's).
        public abstract class RaSynthHook : FutureFoodSynthesizer
        {
            public bool OpenHook(InteractionInstance instance, bool playRouteFail)
            {
                Sim a = instance != null ? instance.InstanceActor : null;
                if (!RaHandOverFor(a)) return OpenOrig(instance, playRouteFail);
                if (!Line.WaitForTurn(instance, SimQueue.WaitBehavior.CutAheadOfLowerPrioritySims, ExitReason.Default, sRaSynthWait)) return false;
                Route route = a.CreateRoute();
                route.PlanToSlot(this, Slot.RoutingSlot_0);
                return RaWalk(a, route, playRouteFail);
            }

            public bool OpenOrig(InteractionInstance instance, bool playRouteFail) { return false; }  // receives FutureFoodSynthesizer.RouteToOpen's original body
        }

        // ---- check ----

        static string RaCounters()
        {
            int[] c = PatchCounters();
            string sites = "";
            for (int i = 0; i < sRaSiteErrors.Length; i++)
                if (sRaSiteErrors[i] > 0) sites += (sites.Length > 0 ? ", " : "") + kRaSites[i] + " " + sRaSiteErrors[i];
            return "reachassist: cases " + c[kRaCases] + " (fire " + c[kRaFire] + ", food " + c[kRaFood] + ", kitchen " + c[kRaKitchen] + ", carry " + c[kRaCarry] + ", cheer " + c[kRaCheer]
                + ", scare " + c[kRaScare] + " (a Sim in the way, kept " + c[kRaRingSim] + "); slot routes " + c[kRaSlot]
                + "); on: walked after the grace " + c[kRaGrace] + ", goal repaired " + c[kRaRepair] + ", clip walks " + c[kRaClip] + ", near spots " + c[kRaNear]
                + ", snaps faded " + c[kRaSnap] + ", snaps unseen " + c[kRaSnapUnseen] + "; kept " + c[kRaKept] + ", walk stopped " + c[kRaStopped] + ", cooling " + c[kRaCooling]
                + "; hand-overs " + c[kRaHandOver] + " (kept, early answer back " + c[kRaHandKept] + "); exempt " + c[kRaExempt] + "; off: would " + c[kRaWould]
                + "; errors " + c[kRaErrors] + (sites.Length > 0 ? " (" + sites + "; last: " + sRaLastError + ")" : "") + "; " + GlMembers((sBuMissing + " " + sRaMissing).Trim())
                + (sRaLast.Length > 0 ? "; last: " + sRaLast : "");
        }

        // ReachUse2Check run: the rules with controls (read-only). Bug case: a household Sim's walk to a fridge whose slot an
        // object covers fails; with reachuse2 + reachuse2hh it walks through the object to the slot (or snaps 2 m at most).
        // result: the counters and the last line.
        public static object ReachUse2Check(string what)
        {
            if (what == "result") return RaCounters();
            if (what != "run") return "reachuse2 <run|result>";
            bool on = ShortcutOn("reachuse2"), hh = ShortcutOn("reachuse2hh");
            const int O = ReachAssistCore.kTaskOther;
            ReachPolicy food = ReachAssistCore.Policy(ReachAssistCore.kTaskFood);
            bool tasks = ReachAssistCore.Task("|Fridge_Have|Interaction`2|", "|FridgeCheap|Fridge|", false, false, ReachUseCore.kNoKind, true) == ReachAssistCore.kTaskFood
                && ReachAssistCore.Task("|ServingContainer+ServingContainer_CleanUp|", "|Plate|ServingContainer|", false, true, ReachUseCore.kSmall, false) == ReachAssistCore.kTaskCarry
                && ReachAssistCore.Task("|Dishwasher+UseDishwasher|", "|DishwasherCheap|Dishwasher|", false, false, ReachUseCore.kNoKind, true) == ReachAssistCore.kTaskKitchen;
            bool steps = ReachAssistCore.Step(food, false, false, true, 3f, false, false, true) == ReachAssistCore.kClip && ReachAssistCore.Step(food, false, false, false, 0f, false, true, true) == ReachAssistCore.kNear
                && ReachAssistCore.Step(food, false, false, false, 0f, false, false, true) == ReachAssistCore.kSnap && ReachAssistCore.PlanKind(10, false) && ReachAssistCore.HandOver(true, HhSharedCore.kGo);
            bool scope = ReachAssistCore.Scope(true, true, on, hh) == HhSharedCore.kGo;
            bool fixedNow = tasks && steps && scope;
            bool ctlTask = ReachAssistCore.Task("|Fire+Extinguish|ExtinguishBase|", "|Fire|", false, false, ReachUseCore.kFire, false) == O
                && ReachAssistCore.Task("|PutDownChild|", "|Sim|", true, true, ReachUseCore.kNoKind, false) == O
                && ReachAssistCore.Task("|TrashPile+CleanUp|", "|TrashPile|", false, false, ReachUseCore.kSmall, true) == O
                && ReachAssistCore.Task("|Toilet+UseToilet|", "|Toilet|", false, false, ReachUseCore.kNoKind, true) == O;
            bool ctlStep = !ReachAssistCore.PlanKind(18, false) && !ReachAssistCore.PlanKind(16, true) && ReachAssistCore.Step(food, false, false, true, 7f, false, false, false) == ReachAssistCore.kKeep
                && !ReachAssistCore.SnapOk(true, 1f, 0f, food.SnapMax, true, false, false) && !ReachAssistCore.SnapOk(true, 1f, 0f, food.SnapMax, false, true, false)
                && !ReachAssistCore.SnapOk(true, 2.5f, 0f, ReachAssistCore.kSnapSlot, false, false, false);
            bool ctlScope = ReachAssistCore.Scope(true, true, false, true) == HhSharedCore.kWould && ReachAssistCore.Scope(true, true, true, false) == HhSharedCore.kExempt;
            bool controls = ctlTask && ctlStep && ctlScope;
            return "reachuse2 check (switch " + (on ? "on" : "off") + ", household " + (hh ? "on" : "off") + "): a kitchen, food or carry task whose spot objects close is done through them=" + fixedNow
                + "; control: fire, a child, reachuse's own case, object use kept=" + ctlTask + ", locked door, a Sim in the way, long clip, snap across a wall, into a locked room or past 2 m kept=" + ctlStep
                + ", scope per switch (household needs the base switch)=" + ctlScope + "; controls ok=" + controls + "; verdict: " + GlVerdict(on && hh, fixedNow, controls, sBuMissing.Length == 0 && sRaMissing.Length == 0)
                + "; " + RaCounters();
        }

        // ReachMoreCheck run: the ring rules with controls (read-only). Bug case: a guest whose ring round the birthday Sim
        // objects close, or a scarer whose spot behind the target is closed, gives up with the route-fail balloon; with
        // reachmore + reachmorehh the walk goes through the objects (or to the nearest place on the ring), never onto a Sim.
        public static object ReachMoreCheck(string what)
        {
            if (what == "result") return RaCounters();
            if (what != "run") return "reachmore <run|result>";
            bool on = ShortcutOn("reachmore"), hh = ShortcutOn("reachmorehh");
            const int O = ReachAssistCore.kTaskOther;
            ReachPolicy cheer = ReachAssistCore.Policy(ReachAssistCore.kTaskCheer), scare = ReachAssistCore.Policy(ReachAssistCore.kTaskScare);
            bool tasks = ReachAssistCore.Task("|ParticipateInBirthdayCelebration|Interaction`2|", "|Sim|", true, false, ReachUseCore.kNoKind, true) == ReachAssistCore.kTaskCheer
                && ReachAssistCore.Task("|Sim+Scare|Sim+BaseScare|Interaction`2|", "|Sim|", true, false, ReachUseCore.kNoKind, true) == ReachAssistCore.kTaskScare;
            bool steps = ReachAssistCore.Step(cheer, false, false, true, 3f, false, false, false) == ReachAssistCore.kClip
                && ReachAssistCore.Step(scare, false, false, false, 0f, false, true, false) == ReachAssistCore.kNear && cheer.SimRing && scare.SimRing;
            bool scope = ReachAssistCore.Scope(true, true, on, hh) == HhSharedCore.kGo;
            bool fixedNow = tasks && steps && scope;
            bool ctlTask = ReachAssistCore.Task("|SocialInteractionA|", "|Sim|", true, false, ReachUseCore.kNoKind, true) == O
                && ReachAssistCore.Task("|Sim+Scare|Sim+BaseScare|", "|Sim|", true, true, ReachUseCore.kNoKind, true) == O
                && ReachAssistCore.Task("|PutDownChild|", "|Sim|", true, true, ReachUseCore.kNoKind, false) == O;
            bool ctlStep = ReachAssistCore.Step(cheer, false, false, false, 0f, false, false, true) == ReachAssistCore.kKeep
                && ReachAssistCore.Step(scare, false, false, true, 3f, true, false, false) != ReachAssistCore.kClip && !ReachAssistCore.PlanKind(16, true) && !ReachAssistCore.PlanKind(18, false);
            bool ctlScope = ReachAssistCore.Scope(true, true, false, true) == HhSharedCore.kWould && ReachAssistCore.Scope(true, true, true, false) == HhSharedCore.kExempt;
            bool controls = ctlTask && ctlStep && ctlScope;
            return "reachmore check (switch " + (on ? "on" : "off") + ", household " + (hh ? "on" : "off") + "): a cheer or scare ring that objects close is walked through them or to its nearest place=" + fixedNow
                + "; control: socials, a carried child, put-downs kept=" + ctlTask + ", no snap, no clip walk ending on a Sim, a Sim in the way or a locked door kept=" + ctlStep
                + ", scope per switch (household needs the base switch)=" + ctlScope + "; controls ok=" + controls + "; verdict: " + GlVerdict(on && hh, fixedNow, controls, sBuMissing.Length == 0)
                + "; " + RaCounters();
        }
    }
}
