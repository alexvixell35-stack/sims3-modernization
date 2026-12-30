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
    //   fireclip: policy kTaskFire (NearFirst, PlaceOk) is #1003's; its FireReach.cs caller was cut at the v0.3.5 release
    //     merge (fireclip runs its own v0.3.4 steps, docs/629 §5), so nothing calls this policy now.
    //   reachprop / reachprophh (docs/642): EA's goals limited to the target's room with no doorway fallback (come and
    //     see), point routes through RouteReach2; policy kTaskComeSee: grace, goal repair, doorway and ring places only.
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
            internal List<RaOpening> Ops;  // the openings of the goal room's doors (RaOpenings), set for the near step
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
                case ReachAssistCore.kTaskComeSee: c[kRpComeSee]++; break;
                case ReachAssistCore.kTaskDance: c[kRpDance]++; break;
                case ReachAssistCore.kTaskCrib: c[kRpCrib]++; break;
                case ReachAssistCore.kTaskMeet: c[kRpMeet]++; break;
            }
        }

        static string RaTaskName(int task)
        {
            return task == ReachAssistCore.kTaskFire ? "fire" : task == ReachAssistCore.kTaskFood ? "food" : task == ReachAssistCore.kTaskKitchen ? "kitchen"
                : task == ReachAssistCore.kTaskCarry ? "carry" : task == ReachAssistCore.kTaskCheer ? "cheer" : task == ReachAssistCore.kTaskScare ? "scare"
                : task == ReachAssistCore.kTaskComeSee ? "come and see" : task == ReachAssistCore.kTaskDance ? "dance" : task == ReachAssistCore.kTaskCrib ? "crib"
                : task == ReachAssistCore.kTaskMeet ? "meet" : "other";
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

        // The goal repair's options (saved first): slot obstruction and footprints near the goal ignored.
        static void RaRepairOptions(Route r, ReachResult res)
        {
            RaSaveOptions(r, res);
            r.SetOption(Route.RouteOption.UserOverrideSlotObstruction, true);
            r.SetOption(Route.RouteOption.DoSlotObstructionChecksUserOverride, false);
            r.SetOption(Route.RouteOption.CheckForFootprintsNearGoals, false);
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
            if (st != ReachUseCore.kStandOk) return st;
            if (q.Policy != null && q.Policy.PlaceOk != null && !q.Policy.PlaceOk(at.x, at.y, at.z)) return ReachUseCore.kStandSight;
            return ReachUseCore.Stand(flat, dy, RaWallOpen(q.LotId, at, q.Goal, q.Ops), reach, ReachAssistCore.kMaxDy);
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
        static int RaResolveBegin(ReachResult res, Sim sim, Route failed, InteractionInstance ia, IGameObject target, ref Vector3 goal, ReachPolicy p, out RoutePlanResult saved, out int d)
        {
            saved = default(RoutePlanResult);
            d = 0;
            res.Policy = p;
            if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || failed == null || p == null) { res.Why = "no Sim or route"; return 0; }
            saved = failed.PlanResult;
            if (!BuValid(goal) && p.SimRing && target != null) goal = p.Task == ReachAssistCore.kTaskCheer && target.Parent != null ? target.Parent.Position : target.Position;  // the ring's centre, as EA plans it
            if (!BuValid(goal)) goal = failed.GetApproximateOriginalDestination();
            if (!BuValid(goal) && target != null) goal = target.Position;
            res.Goal = goal;
            res.Head = BuWho(sim) + " " + sim.FullName + ", " + (ia != null ? ia.GetType().Name : "?") + " -> " + (target != null ? target.GetType().Name : "?") + " at "
                + BuAt(goal) + " (" + RaTaskName(p.Task) + ", " + saved.mType + ")";
            bool blockerSim = saved.mBlockerType == RouteBlockerType.Sim || (saved.mBlockerObjectId != 0 && GameObject.GetObject(new ObjectGuid(saved.mBlockerObjectId)) is Sim);
            if (p.SimRing && blockerSim && ReachAssistCore.PlanKind((int)saved.mType, false)) PatchCounters()[kRaRingSim]++;
            if (!BuValid(goal) || (target is Sim && !p.SimRing) || !BuSimOk(sim) || !ReachAssistCore.PlanKind((int)saved.mType, blockerSim)) { res.Why = "not a closed spot"; return 0; }
            int[] c = PatchCounters();
            c[kRaCases]++;
            RaCountTask(p.Task);
            d = RaScope(sim, p);
            if (d == HhSharedCore.kWould) { c[kRaWould]++; res.Why = "off"; RaLine(res.Head + ": off, would"); return 0; }
            if (d != HhSharedCore.kGo) { c[kRaExempt]++; res.Why = "out of scope"; return 0; }
            if (RaCooling(sim, goal)) { c[kRaCooling]++; res.Why = "cooling down"; return 0; }
            res.Tried = true;
            Lot lot = LotManager.GetLotAtPoint(goal);
            if (lot == null || lot.IsWorldLot || sim.LotCurrent != lot) { RaKeep(sim, res, "the goal is on the world lot or another lot"); return 0; }
            res.LotId = lot.LotId;

            return p.Grace ? 1 : 2;
        }

        // Begin, the grace, the rest: this frame holds game types, a struct and tokens only.
        static void RaResolveHeld(long rt, Sim sim, Route failed, InteractionInstance ia, IGameObject target, Vector3 goal, long pt)
        {
            RoutePlanResult saved;
            int d;
            int s = RaResolveBegin2(rt, sim, failed, ia, target, ref goal, pt, out saved, out d);
            if (s == 0) return;
            if (s == 1 && RaGraceWait(sim, failed, saved)) { RaGraceGo(rt, failed, saved); return; }
            RaResolveRest(rt, sim, failed, goal, saved, d);
        }

        static int RaResolveBegin2(long rt, Sim sim, Route failed, InteractionInstance ia, IGameObject target, ref Vector3 goal, long pt, out RoutePlanResult saved, out int d)
        {
            ReachResult res = SaveHold.Get<ReachResult>(rt);
            saved = default(RoutePlanResult);
            d = 0;
            if (res == null) return 0;
            return RaResolveBegin(res, sim, failed, ia, target, ref goal, SaveHold.Get<ReachPolicy>(pt), out saved, out d);
        }

        static void RaGraceGo(long rt, Route failed, RoutePlanResult saved)
        {
            ReachResult res = SaveHold.Get<ReachResult>(rt);
            if (res == null) { failed.PlanResult = saved; return; }  // a load in the grace: the game's failed plan
            RaGo(res, ReachAssistCore.kGrace, failed, PatchCounters());
        }

        static void RaTryFail(long rt, Route failed, RoutePlanResult saved0, Exception e)
        {
            RaError(0, e);
            ReachResult res = SaveHold.Get<ReachResult>(rt);
            try { if (res != null) RaRestore(failed, res); if (failed != null) failed.PlanResult = saved0; } catch (Exception) { }  // the game's answer
            if (res != null) { res.Step = ReachAssistCore.kKeep; res.Walk = null; res.Why = "error"; }
        }

        // Part 2 (after the grace): the plans may sleep, so this frame and RaNear / RaNearRing hold the token, game values
        // and primitives only; res comes back from SaveHold in the helpers (null after a load = the game's failed plan,
        // with the old route options put back).
        static void RaResolveRest(long rt, Sim sim, Route failed, Vector3 goal, RoutePlanResult saved, int d)
        {
            int opts;
            if (!RaRestBegin(rt, sim, failed, saved, out opts)) return;
            // 2. the goal repair: slot obstruction and footprints near the goal ignored, a normal walk
            RoutePlanResult pr = failed.Plan();
            bool nearFirst, clipWalk;
            if (!RaRepaired(rt, sim, failed, goal, saved, pr, opts, out nearFirst, out clipWalk)) return;
            // 4 before 3 (NearFirst: fire): a normal walk to a place in reach, the doorway first, before walking through objects
            Route near = null;
            if (nearFirst)
            {
                near = RaNear(sim, rt, goal, failed.ExecutionFromNonSimTaskIsSafe);
                if (!RaNearFirstEnd(rt, failed, saved, opts, near)) return;
            }
            // 3. the clip walk
            if (clipWalk)
            {
                failed.SetOption(Route.RouteOption.PassThroughObjects, true);
                pr = failed.Plan();
                if (!RaClipped(rt, sim, failed, saved, pr, opts)) return;
            }
            if (!RaBack(rt, failed, saved, opts)) return;
            // 4. the near spot
            if (!nearFirst) near = RaNear(sim, rt, goal, failed.ExecutionFromNonSimTaskIsSafe);
            RaLast(rt, sim, failed, goal, saved, d, opts, near);
        }

        // False in the helpers below: the case is over (answered, or gone during a plan).
        static bool RaRestBegin(long rt, Sim sim, Route failed, RoutePlanResult saved, out int opts)
        {
            opts = 0;
            ReachResult res = SaveHold.Get<ReachResult>(rt);
            if (res == null) { if (failed != null) failed.PlanResult = saved; return false; }
            if (sim.HasBeenDestroyed || sim.HasExitReason()) { res.Step = ReachAssistCore.kKeep; res.Walk = null; res.Why = "cancelled or gone during the grace"; return false; }  // the game's failure: no repair, clip or snap, no cooldown
            RaRepairOptions(failed, res);
            opts = (res.OptObjects ? 1 : 0) | (res.OptOverride ? 2 : 0) | (res.OptChecks ? 4 : 0) | (res.OptNear ? 8 : 0);
            return true;
        }

        // The record, or null after putting the route back as the game had it (RaRestore without the record).
        static ReachResult RaHeld(long rt, Route failed, RoutePlanResult saved, int opts)
        {
            ReachResult res = SaveHold.Get<ReachResult>(rt);
            if (res != null) return res;
            failed.SetOption(Route.RouteOption.PassThroughObjects, (opts & 1) != 0);
            failed.SetOption(Route.RouteOption.UserOverrideSlotObstruction, (opts & 2) != 0);
            failed.SetOption(Route.RouteOption.DoSlotObstructionChecksUserOverride, (opts & 4) != 0);
            failed.SetOption(Route.RouteOption.CheckForFootprintsNearGoals, (opts & 8) != 0);
            failed.PlanResult = saved;
            return null;
        }

        static bool RaRepaired(long rt, Sim sim, Route failed, Vector3 goal, RoutePlanResult saved, RoutePlanResult pr, int opts, out bool nearFirst, out bool clipWalk)
        {
            nearFirst = clipWalk = false;
            ReachResult res = RaHeld(rt, failed, saved, opts);
            if (res == null) return false;
            ReachPolicy p = res.Policy;
            if (ReachAssistCore.Step(p, false, pr.Succeeded() && RaPlaceOk(p, pr.mDestination), false, 0f, false, false, false) == ReachAssistCore.kRepair) { RaGo(res, ReachAssistCore.kRepair, failed, PatchCounters()); return false; }
            res.Ops = RaDoors(sim, p) ? RaOpenings(sim, sim.LotCurrent, goal, World.GetRoomId(goal)) : null;
            nearFirst = p.NearFirst; clipWalk = p.ClipWalk;
            if (nearFirst) { RaRestore(failed, res); failed.PlanResult = saved; }
            return true;
        }

        static bool RaNearFirstEnd(long rt, Route failed, RoutePlanResult saved, int opts, Route near)
        {
            ReachResult res = RaHeld(rt, failed, saved, opts);
            if (res == null) return false;
            if (near != null) { res.At = near.PlanResult.mDestination; RaGo(res, ReachAssistCore.kNear, near, PatchCounters()); return false; }
            RaRepairOptions(failed, res);
            return true;
        }

        static bool RaClipped(long rt, Sim sim, Route failed, RoutePlanResult saved, RoutePlanResult pr, int opts)
        {
            ReachResult res = RaHeld(rt, failed, saved, opts);
            if (res == null) return false;
            ReachPolicy p = res.Policy;
            bool ok = pr.Succeeded() && RaPlaceOk(p, pr.mDestination);
            float len = ok ? (pr.mDistanceTotal > 0f ? pr.mDistanceTotal : failed.GetRouteLength()) : 0f;
            if (ReachAssistCore.Step(p, false, false, ok, len, ok && BuSimAt(pr.mDestination, sim, sim.LotCurrent), false, false) != ReachAssistCore.kClip) return true;
            res.At = pr.mDestination;
            RaGo(res, ReachAssistCore.kClip, failed, PatchCounters());
            return false;
        }

        static bool RaBack(long rt, Route failed, RoutePlanResult saved, int opts)
        {
            ReachResult res = RaHeld(rt, failed, saved, opts);
            if (res == null) return false;
            RaRestore(failed, res);
            failed.PlanResult = saved;
            return true;
        }

        static void RaLast(long rt, Sim sim, Route failed, Vector3 goal, RoutePlanResult saved, int d, int opts, Route near)
        {
            ReachResult res = RaHeld(rt, failed, saved, opts);
            if (res == null) return;
            ReachPolicy p = res.Policy;
            if (near != null)
            {
                res.At = near.PlanResult.mDestination;
                { RaGo(res, ReachAssistCore.kNear, near, PatchCounters()); return; }
            }
            // 5. the faded snap
            Vector3 from = sim.Position;
            LotLocation loc = default(LotLocation);
            World.GetLotLocationAtFloor(goal, ref loc);
            bool locked = loc.mRoom != sim.RoomId && HhDoorLockedAgainst(sim, sim.LotCurrent, loc.mRoom);
            bool snapOk = ReachAssistCore.SnapRun(!saved.Succeeded(), d) && ReachAssistCore.SnapOk(true, BuFlat(from, goal), goal.y - from.y, p.SnapMax, RuWall(res.LotId, from, goal), locked, BuSimAt(goal, sim, sim.LotCurrent));
            if (ReachAssistCore.Step(p, false, false, false, 0f, false, false, snapOk) == ReachAssistCore.kSnap)
            {
                res.Step = ReachAssistCore.kSnap; res.At = goal; res.Why = "snap " + BuFlat(from, goal).ToString("0.0") + " m";
                return;  // counted in Finish, where it is done
            }
            RaKeep(sim, res, "no repaired goal, no clip walk, no near spot within " + p.Reach.ToString("0.0") + " m, no snap (" + BuFlat(from, goal).ToString("0.0") + " m"
                + (locked ? ", a locked room" : "") + (res.NearWhy.Length > 0 ? "; " + res.NearWhy : "") + ")");
        }

        // Step 4, second try: places on rings round the goal and out through the doorways of its room (RaPlacesPlan, shared
        // with reachuse, viewlenient and socialreach through RuNearPlan). Reaches the doorway of a small room whose ring lies
        // behind its walls (a Sim in a closet), never through a wall or into a room locked against the Sim.
        static Route RaNearRing(Sim sim, long rt, bool safeFromNonSimTask)
        {
            Vector3 g;
            float min, reach;
            ulong lotId;
            bool locked;
            long ops;
            if (!RaRingArgs(sim, rt, out g, out min, out reach, out lotId, out locked, out ops)) return null;
            long ok = RaOkHold(rt, reach);
            string why;
            Route r;
            try { r = RaPlacesPlan(sim, g, min, reach, lotId, safeFromNonSimTask, ops, locked, ok, out why); }
            finally { SaveHold.Drop(ops); SaveHold.Drop(ok); }
            if (r == null) RaNearWhy(rt, why);
            return r;
        }

        static bool RaRingArgs(Sim sim, long rt, out Vector3 g, out float min, out float reach, out ulong lotId, out bool locked, out long ops)
        {
            g = Vector3.Invalid; min = reach = 0f; lotId = 0; locked = false; ops = 0;
            ReachResult res = SaveHold.Get<ReachResult>(rt);
            if (res == null || res.Ops == null) return false;
            g = res.Goal; min = res.Policy.MinDist; reach = res.Policy.Reach; lotId = res.LotId;
            int goalRoom = World.GetRoomId(g);
            locked = goalRoom != sim.RoomId && HhDoorLockedAgainst(sim, sim.LotCurrent, goalRoom);
            ops = SaveHold.Put(res.Ops);
            return true;
        }

        static long RaOkHold(long rt, float reach)
        {
            return SaveHold.Put(new RaPlaceAt(delegate(Vector3 at) { return RaStandHeld(rt, at, reach) == ReachUseCore.kStandOk; }));
        }

        static long RaTestHold(long rt, float reach)
        {
            return SaveHold.Put(new RuStandAt(delegate(Vector3 at) { return RaStandHeld(rt, at, reach); }));
        }

        static int RaStandHeld(long rt, Vector3 at, float reach)
        {
            ReachResult res = SaveHold.Get<ReachResult>(rt);
            return res == null ? ReachUseCore.kStandFar : RaStand(at, res, reach);
        }

        static void RaNearWhy(long rt, string why)
        {
            ReachResult res = SaveHold.Get<ReachResult>(rt);
            if (res != null) res.NearWhy = why;
        }

        // Step 4: the planner's one nearest place (RuNearPlan's two passes, without its ring fallback), then RaNearRing.
        static Route RaNear(Sim sim, long rt, Vector3 goal, bool safe)
        {
            float min, reach;
            ulong lotId;
            if (!RaNearArgs(rt, out min, out reach, out lotId)) return null;
            int stand;
            Route near;
            long t = RaTestHold(rt, reach);
            try { near = RuNearPlan(sim, goal, min, reach, lotId, safe, RouteOrientationPreference.TowardsObject, t, out stand, false); }
            finally { SaveHold.Drop(t); }
            return near ?? RaNearRing(sim, rt, safe);
        }

        static bool RaNearArgs(long rt, out float min, out float reach, out ulong lotId)
        {
            min = reach = 0f; lotId = 0;
            ReachResult res = SaveHold.Get<ReachResult>(rt);
            if (res == null || res.Policy.Reach <= 0f) return false;
            min = res.Policy.MinDist; reach = res.Policy.Reach; lotId = res.LotId;
            return true;
        }

        // v0.3.5 release merge: reachuse2's tasks (fire, food, kitchen, carry; ON since v0.3.4) get the goal room's door
        // openings and the ring places only where reachdoor is in scope, so with reachdoor off they run as in v0.3.4; the new
        // tasks (cheer .. child: reachmore, reachprop, reachplay) always get them.
        static bool RaDoors(Sim sim, ReachPolicy p) { return p.Task > ReachAssistCore.kTaskCarry || RdScope(sim) == HhSharedCore.kGo; }

        static bool RaPlaceOk(ReachPolicy p, Vector3 at) { return p.PlaceOk == null || BuValid(at) && p.PlaceOk(at.x, at.y, at.z); }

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
            Vector3 goal, face;
            bool setFace, fade;
            int st = RaFinishPre(sim, failed, res, walked, out goal, out face, out setFace, out fade);
            if (st != kFinSnap) return st == kFinYes;
            HhSnap(sim, goal, face, setFace, fade);
            RaSnapTail(failed, res, goal, fade);
            return true;
        }

        // Save stack (review 2026-12-20): the faded snap sleeps, so a live caller (RaEnd) runs Pre, the snap and the tail in
        // frames that hold the token and game values only; RaFinish above is the same three steps for the frozen copies.
        const int kFinNo = 0, kFinYes = 1, kFinSnap = 2;  // kFinSnap: the snap to goal is due (nothing moved yet)

        static int RaFinishPre(Sim sim, Route failed, ReachResult res, bool walked, out Vector3 goal, out Vector3 face, out bool setFace, out bool fade)
        {
            goal = face = Vector3.Invalid; setFace = fade = false;
            int[] c = PatchCounters();
            RaRestore(failed, res);
            if (res.Step == ReachAssistCore.kKeep || sim == null || sim.HasBeenDestroyed || sim.HasExitReason()) return kFinNo;
            if (res.Step == ReachAssistCore.kSnap)
            {
                Vector3 at = sim.Position, to = new Vector3(res.Goal.x - at.x, 0f, res.Goal.z - at.z);
                goal = res.Goal;
                setFace = to.x * to.x + to.z * to.z > 0.0001f;
                face = setFace ? to.Normalize() : Vector3.Invalid;
                fade = HhSnapSeen(sim, goal);
                return kFinSnap;
            }
            return RaFinishWalked(sim, failed, res, walked, c) ? kFinYes : kFinNo;
        }

        static void RaSnapTail(Route failed, ReachResult res, Vector3 goal, bool fade)
        {
            PatchCounters()[fade ? kRaSnap : kRaSnapUnseen]++;
            RaAnswer(failed, goal);
            RaLine(res.Head + ": " + res.Why + (fade ? ", faded" : ", unseen"));
            RpArrived(res.Policy != null ? res.Policy.Task : ReachAssistCore.kTaskOther);
        }

        // The live caller's end: the record is read from the token before and after the snap; a record lost to a load in
        // between still answers "arrived" (the Sim stands on the goal).
        static bool RaSnapTailHeld(Route failed, long h, Vector3 goal, bool fade)
        {
            ReachResult res = SaveHold.Get<ReachResult>(h);
            if (res == null) { RaAnswer(failed, goal); return true; }
            RaSnapTail(failed, res, goal, fade);
            return true;
        }

        static bool RaFinishWalked(Sim sim, Route failed, ReachResult res, bool walked, int[] c)
        {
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
            RpArrived(res.Policy != null ? res.Policy.Task : ReachAssistCore.kTaskOther);
            return true;
        }

        // The public entry for every blocked-target fix (API: docs/626). See ReachAssistCore.cs for the order.
        public static class ReachAssist
        {
            // Plans only, never walks; with policy.Grace it waits the shared grace first (call from the Sim's own task).
            // Frozen callers (RouteReach2_v035) get the result itself; live code uses TryResolveHeld and a token (docs/873).
            public static ReachResult TryResolve(Sim sim, Route failed, InteractionInstance ia, IGameObject target, Vector3 goal, ReachPolicy policy)
            {
                long pt = SaveHold.Put(policy), rt = 0;
                try
                {
                    rt = TryResolveHeld(sim, failed, ia, target, goal, pt);
                    return SaveHold.Get<ReachResult>(rt) ?? new ReachResult();
                }
                finally { SaveHold.Drop(pt); SaveHold.Drop(rt); }
            }

            // The same, the sleeping frames keep only tokens: the policy in (pt) and the result out (the caller drops it).
            // The result is null (Get) after a load: the caller answers as the game would.
            internal static long TryResolveHeld(Sim sim, Route failed, InteractionInstance ia, IGameObject target, Vector3 goal, long pt)
            {
                RoutePlanResult saved0 = failed != null ? failed.PlanResult : default(RoutePlanResult);
                long rt = SaveHold.Put(new ReachResult());
                bool ok = false;
                try
                {
                    try { RaResolveHeld(rt, sim, failed, ia, target, goal, pt); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { RaTryFail(rt, failed, saved0, e); }
                    ok = true;
                    return rt;
                }
                finally { if (!ok) SaveHold.Drop(rt); }
            }

            // After the caller walked res.Walk (walked = its answer; true for a snap or a plan handed back unwalked).
            public static bool Finish(Sim sim, Route failed, ReachResult res, bool walked)
            {
                try { return res != null && RaFinish(sim, failed, res, walked); }
                catch (ResetException) { throw; }
                catch (Exception e) { RaError(1, e); return false; }
            }

            public static bool Finish(Sim sim, Route failed, ReachResult res) { return Finish(sim, failed, res, true); }

            // The live form (RaEnd): the record stays in SaveHold, so no frame that can sleep holds it. -1 = record gone (the game's answer);
            // else 0 / 1 = the task goes on false / true.
            public static int FinishHeld(Sim sim, Route failed, long h, bool walked)
            {
                Vector3 goal, face;
                bool setFace, fade;
                int st = FinishPre(sim, failed, h, walked, out goal, out face, out setFace, out fade);
                if (st != kFinSnap) return st;
                try
                {
                    HhSnap(sim, goal, face, setFace, fade);
                    return RaSnapTailHeld(failed, h, goal, fade) ? 1 : 0;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { RaError(1, e); return 0; }
            }

            static int FinishPre(Sim sim, Route failed, long h, bool walked, out Vector3 goal, out Vector3 face, out bool setFace, out bool fade)
            {
                goal = face = Vector3.Invalid; setFace = fade = false;
                ReachResult res = SaveHold.Get<ReachResult>(h);
                if (res == null) return -1;
                try { return RaFinishPre(sim, failed, res, walked, out goal, out face, out setFace, out fade); }
                catch (ResetException) { throw; }
                catch (Exception e) { RaError(1, e); return 0; }
            }
        }

        // ---- reachuse2: the tasks, point routes (RouteReach2 in BlockedUse.cs) and slot routes (BuBegin) ----

        static int RaTaskOf(Sim sim, InteractionInstance ia, bool atTarget)
        {
            string names;
            return RaTaskOf(sim, ia, atTarget, out names);
        }

        // names: the interaction's class chain (ReachAssistCore.Policy(task, names) takes its own dance ring)
        static int RaTaskOf(Sim sim, InteractionInstance ia, bool atTarget, out string names)
        {
            names = null;
            if (ia == null) return ReachAssistCore.kTaskOther;
            IGameObject t = ia.Target;
            names = RuNames(ia.GetType());
            return ReachAssistCore.Task(names, t != null ? RuNames(t.GetType()) : "", t is Sim, sim.GetObjectInRightHand() != null, RuKindOf(ia), atTarget);
        }

        // A failed point plan in DoRoute: reachuse2's case? Null = not one (counts nothing).
        static ReachPolicy RaPointCase(Sim sim, Route r)
        {
            if (sim == null || sim.HasBeenDestroyed || BuIsSlotRoute(r)) return null;
            InteractionInstance ia = sim.CurrentInteraction;
            IGameObject t = ia != null ? ia.Target : null;
            Vector3 goal = r.GetApproximateOriginalDestination();
            if (t == null || !BuValid(goal)) return null;
            string names;
            int task = RaTaskOf(sim, ia, t is Terrain || BuFlat(goal, t.Position) <= kRuGoalSlack, out names);
            return task == ReachAssistCore.kTaskOther || ReachAssistCore.SlotOnly(task) ? null : ReachAssistCore.Policy(task, names);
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
                string head = BuWho(sim) + " " + sim.FullName + ", " + ia.GetType().Name + " -> " + obj.GetType().Name + " 0x" + obj.ObjectId.Value.ToString("X") + " (" + RaTaskName(task) + ", slot)";
                if (d == HhSharedCore.kWould) { c[kRaWould]++; RaLine(head + ": off, would"); return null; }
                if (d != HhSharedCore.kGo) { c[kRaExempt]++; return null; }
                if (RaCooling(sim, obj.Position)) { c[kRaCooling]++; return null; }
                c[kRaSlot]++;
                if (p.SnapMax > 0f) p.SnapMax = ReachAssistCore.kSnapSlot;  // a policy that never snaps (crib, a jig's slot) keeps 0
                RaLine(head + ": blockeduse's steps");
                return p;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { RaError(3, e); return null; }
        }

        // From BuApproach for an assisted slot case: the step's counters, the cooldown of a kept case.
        static void RaSlotStep(Sim sim, GameObject obj, ReachPolicy p, int buStep, bool faded)
        {
            int[] c = PatchCounters();
            if (buStep == BlockedUseCore.kClip) { c[p.ClipWalk ? kRaClip : kRaRepair]++; RpArrived(p.Task); }  // a walk planned to the slot
            else if (buStep == BlockedUseCore.kSnap) { c[faded ? kRaSnap : kRaSnapUnseen]++; RpArrived(p.Task); }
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
