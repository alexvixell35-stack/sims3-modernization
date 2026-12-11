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
    // Never: a Sim as target, a locked door (no plan passes walls or portals the planner refuses), a snap into a room the
    // player locked against the Sim, across a wall, to another level or lot. The Sim keeps its object and its order: nothing
    // is redirected. Humans only. Off = compare mode: counted, nothing done. reachuse2log writes one line per act. A kept case
    // cools down kRaCooldownMinutes. Counters 8000-8019. Check: ReachUse2Check.
    public static partial class Fixes
    {
        const int kRaCases = 8000, kRaWould = 8001, kRaExempt = 8002, kRaGrace = 8003, kRaRepair = 8004, kRaClip = 8005, kRaNear = 8006,
            kRaSnap = 8007, kRaSnapUnseen = 8008, kRaKept = 8009, kRaCooling = 8010, kRaStopped = 8011, kRaHandOver = 8012, kRaHandKept = 8013,
            kRaErrors = 8014, kRaFire = 8015, kRaFood = 8016, kRaKitchen = 8017, kRaCarry = 8018, kRaSlot = 8019;
        const float kRaCooldownMinutes = 30f;
        const int kRaMaxCool = 256;

        public sealed class ReachResult
        {
            public int Step;
            public Route Walk;
            public Vector3 At = Vector3.Invalid;
            public string Why = "";
            public bool Cancelled;  // the Sim was cancelled or destroyed during the grace: answer false, run no other rule, no cooldown
            public bool Tried;  // the case was in scope and the steps ran (kKeep with Tried: the game's answer, and it cools down)
            internal Vector3 Goal; internal ulong LotId; internal ReachPolicy Policy; internal string Head = "";
            internal bool OptSet, OptObjects, OptOverride, OptChecks, OptNear;
            internal RoutePlanResult Saved;  // the failed plan, given back when a walk of ours ends on a Sim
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
                // clipanim (ClipAnimCore.kTaskAnim): its own slots, counted by RaN / CaN
            }
        }

        static string RaTaskName(int task)
        {
            return task == ReachAssistCore.kTaskFire ? "fire" : task == ReachAssistCore.kTaskFood ? "food" : task == ReachAssistCore.kTaskKitchen ? "kitchen"
                : task == ReachAssistCore.kTaskCarry ? "carry" : task == ClipAnimCore.kTaskAnim ? "anim" : "other";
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
            int t0 = System.Environment.TickCount, ms = HhGraceMs(sim);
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
            return st != ReachUseCore.kStandOk ? st : ReachUseCore.Stand(flat, dy, RuWall(q.LotId, at, q.Goal), reach, ReachAssistCore.kMaxDy);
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
            RaN(res.Policy, kRaKept, kCaKept);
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
            res.Saved = saved;
            if (!BuValid(goal)) goal = failed.GetApproximateOriginalDestination();
            if (!BuValid(goal) && target != null) goal = target.Position;
            res.Goal = goal;
            res.Head = BuWho(sim) + " " + sim.FullName + ", " + (ia != null ? ia.GetType().Name : "?") + " -> " + (target != null ? target.GetType().Name : "?") + " at "
                + BuAt(goal) + " (" + RaTaskName(p.Task) + ", " + saved.mType + ")";
            bool blockerSim = saved.mBlockerType == RouteBlockerType.Sim || (saved.mBlockerObjectId != 0 && GameObject.GetObject(new ObjectGuid(saved.mBlockerObjectId)) is Sim);
            if (!BuValid(goal) || target is Sim || !BuSimOk(sim) || !ReachAssistCore.PlanKind((int)saved.mType, blockerSim)) { res.Why = "not a closed spot"; return res; }
            int[] c = PatchCounters();
            RaN(p, kRaCases, kCaCases);
            CaN(p, kCaPoint);
            RaCountTask(p.Task);
            int d = RaScope(sim, p);
            if (d == HhSharedCore.kWould) { RaN(p, kRaWould, kCaWould); res.Why = "off"; return res; }
            if (d != HhSharedCore.kGo) { RaN(p, kRaExempt, kCaExempt); res.Why = "out of scope"; return res; }
            if (RaCooling(sim, goal)) { RaN(p, kRaCooling, kCaCooling); res.Why = "cooling down"; return res; }
            res.Tried = true;
            bool order = HhPlayerOrder(ia);  // no near spot for it, whatever the policy (ReachAssistCore.NearOk)
            if (p.Strict && order) c[kCaOrder]++;
            Lot lot = LotManager.GetLotAtPoint(goal);
            if (lot == null || lot.IsWorldLot || sim.LotCurrent != lot) return RaKeep(sim, res, "the goal is on the world lot or another lot");
            res.LotId = lot.LotId;

            // 1. the grace
            Vector3 targetAt = target != null ? target.Position : goal;
            if (p.Grace)
            {
                if (RaGraceWait(sim, failed, saved)) return RaGo(res, ReachAssistCore.kGrace, failed, c);
                // a cancel during the grace stops every policy; no cooldown: the player's next order is a fresh case (review 1211 r2-clip #5, #11)
                if (HhSharedCore.GraceCancelled(sim.HasBeenDestroyed, !sim.HasBeenDestroyed && sim.HasExitReason()))
                {
                    res.Step = ReachAssistCore.kKeep; res.Walk = null; res.Cancelled = true; res.Why = "cancelled during the grace";
                    RaN(p, kRaStopped, kCaStopped);
                    RaLine(res.Head + ": kept, " + res.Why);
                    return res;
                }
                // read again after the 2-3 s: a plate that was cleared or carried off must not be walked or snapped to (review 1211 r2-clip #9)
                GameObject tg = target as GameObject;
                bool targetOk = tg == null || !tg.HasBeenDestroyed;
                if (HhSharedCore.GraceStale(BuSimOk(sim) && sim.LotCurrent == lot, targetOk, targetOk && target != null ? BuFlat(targetAt, target.Position) : 0f, kRuGoalSlack))
                    return RaKeep(sim, res, "the Sim or the target changed during the grace");
            }
            // 2. the goal repair: slot obstruction and footprints near the goal ignored, a normal walk
            RaSaveOptions(failed, res);
            failed.SetOption(Route.RouteOption.UserOverrideSlotObstruction, true);
            failed.SetOption(Route.RouteOption.DoSlotObstructionChecksUserOverride, false);
            failed.SetOption(Route.RouteOption.CheckForFootprintsNearGoals, false);
            RoutePlanResult pr = failed.Plan();
            // the game's own "ended on a Sim" test is off with CheckForFootprintsNearGoals: ours at plan time here, and after the walk in RaFinish
            bool repairOk = ReachAssistCore.RepairOk(pr.Succeeded(), pr.Succeeded() && BuSimAt(pr.mDestination, sim, sim.LotCurrent));
            if (repairOk && p.Strict && !CaEndOk(sim, pr.mDestination, lot, true)) repairOk = false;  // clipanim: the repaired goal is a free place too
            if (ReachAssistCore.Step(p, false, repairOk, false, 0f, false, false, false) == ReachAssistCore.kRepair) return RaGo(res, ReachAssistCore.kRepair, failed, c);
            // 3. the clip walk
            if (p.ClipWalk)
            {
                failed.SetOption(Route.RouteOption.PassThroughObjects, true);
                pr = failed.Plan();
                bool ok = pr.Succeeded() && (!p.Strict || CaEndOk(sim, pr.mDestination, lot, true));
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
            bool nearAllowed = ReachAssistCore.NearOk(order, p.Reach);
            if (p.Strict && !nearAllowed) c[kCaNearOrder]++;
            Route near = nearAllowed ? RuNearPlan(sim, goal, p.MinDist, p.Reach, res.LotId, failed.ExecutionFromNonSimTaskIsSafe, RouteOrientationPreference.TowardsObject,
                delegate(Vector3 at) { return RaStand(at, res, p.Reach); }, out stand) : null;
            if (near != null)
            {
                res.At = near.PlanResult.mDestination;
                return RaGo(res, ReachAssistCore.kNear, near, c);
            }
            // 5. the faded snap
            Vector3 from = sim.Position;
            int end = HhSnapEnd(sim, goal, p.SnapMax);  // same room and level, lock, privacy, Sim, crib (review 1211 r2-clip #2, #3, #15)
            bool snapOk = ReachAssistCore.SnapOk(true, BuFlat(from, goal), goal.y - from.y, p.SnapMax, RuWall(res.LotId, from, goal), end != HhSharedCore.kEndOk, end == HhSharedCore.kEndSim);
            // clipanim: the same shared end test (its own-room rule is HhSnapEnd's), plus EA's free-place test and "only after
            // the act's own plan failed"; a refusal by either is counted in its own slot (too far is not a refusal)
            bool endRefused = end != HhSharedCore.kEndOk && end != HhSharedCore.kEndFar;
            if (p.Strict && (endRefused || (snapOk && !ClipAnimCore.SnapOk(CaEndOk(sim, goal, lot, false), end == HhSharedCore.kEndOk, !failed.PlanResult.Succeeded()))))
            {
                snapOk = false;
                c[kCaSnapRefused]++;
            }
            if (ReachAssistCore.Step(p, false, false, false, 0f, false, false, snapOk) == ReachAssistCore.kSnap)
            {
                res.Step = ReachAssistCore.kSnap; res.At = goal; res.Why = "snap " + BuFlat(from, goal).ToString("0.0") + " m";
                return res;  // counted in Finish, where it is done
            }
            return RaKeep(sim, res, "no repaired goal, no clip walk, " + (order ? "a player's order: no near spot" : "no near spot within " + p.Reach.ToString("0.0") + " m") + ", no snap (" + BuFlat(from, goal).ToString("0.0") + " m"
                + (end != HhSharedCore.kEndOk ? ", " + kHhEndWhy[end] : "") + ")");
        }

        static ReachResult RaGo(ReachResult res, int step, Route walk, int[] c)
        {
            res.Step = step; res.Walk = walk; res.Why = RaStepName(step);
            RaN(res.Policy, step == ReachAssistCore.kGrace ? kRaGrace : step == ReachAssistCore.kRepair ? kRaRepair : step == ReachAssistCore.kClip ? kRaClip : kRaNear,
                step == ReachAssistCore.kGrace ? kCaGrace : step == ReachAssistCore.kRepair ? kCaRepair : step == ReachAssistCore.kClip ? kCaClip : kCaNear);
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
                RaN(res.Policy, fade ? kRaSnap : kRaSnapUnseen, fade ? kCaSnap : kCaSnapUnseen);
                RaAnswer(failed, res.Goal);
                RaLine(res.Head + ": " + res.Why + (fade ? ", faded" : ", unseen"));
                return true;
            }
            if (!walked)
            {
                RaN(res.Policy, kRaStopped, kCaStopped);
                if (HhSharedCore.StoppedCools(false, false, sim.HasExitReason())) RaCoolSet(sim, res.Goal);  // review 1211 r2-clip #10
                return false;
            }
            // A Sim that came to the end during the walk is stood on: the route gets its failed plan back and the game answers
            // (its route-fail step leads the Sim away). The grace walk is the game's own plan with its own test.
            if (ReachAssistCore.EndOnSim(res.Step, BuSimAt(sim.Position, sim, sim.LotCurrent)))
            {
                RaN(res.Policy, kRaStopped, kCaStopped);
                RaCoolSet(sim, res.Goal);
                if (failed != null) failed.PlanResult = res.Saved;
                RaLine(res.Head + ": kept, the " + RaStepName(res.Step) + " ended on a Sim");
                return false;
            }
            if (res.Step == ReachAssistCore.kNear)
            {
                if (RaStand(sim.Position, res, res.Policy.Reach + kRuArriveSlack) != ReachUseCore.kStandOk)
                {
                    RaN(res.Policy, kRaStopped, kCaStopped);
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

        // slotRoute: the failed plan goes to routing slots. A task reachuse2 does not take may be clipanim's (ClipAnim.cs).
        static int RaTaskOf(Sim sim, InteractionInstance ia, bool atTarget, bool slotRoute)
        {
            if (ia == null) return ReachAssistCore.kTaskOther;
            IGameObject t = ia.Target;
            string names = RuNames(ia.GetType()), target = t != null ? RuNames(t.GetType()) : "";
            int task = ReachAssistCore.Task(names, target, t is Sim, sim.GetObjectInRightHand() != null, RuKindOf(ia), atTarget);
            if (task != ReachAssistCore.kTaskOther) return task;
            return ClipAnimCore.Mine(ClipAnimCore.Act(names, target, t is Sim), slotRoute, atTarget) ? ClipAnimCore.kTaskAnim : ReachAssistCore.kTaskOther;
        }

        static ReachPolicy RaPolicy(int task) { return task == ClipAnimCore.kTaskAnim ? ClipAnimCore.Policy() : ReachAssistCore.Policy(task); }

        // one count: clipanim's cases have their own slots (9300-9319), every other task reachuse2's
        static void RaN(ReachPolicy p, int raSlot, int caSlot) { PatchCounters()[p != null && p.Task == ClipAnimCore.kTaskAnim ? caSlot : raSlot]++; }

        // A failed point plan in DoRoute: reachuse2's case? Null = not one (counts nothing).
        static ReachPolicy RaPointCase(Sim sim, Route r)
        {
            if (sim == null || sim.HasBeenDestroyed || BuIsSlotRoute(r)) return null;
            InteractionInstance ia = sim.CurrentInteraction;
            IGameObject t = ia != null ? ia.Target : null;
            Vector3 goal = r.GetApproximateOriginalDestination();
            if (t == null || !BuValid(goal)) return null;
            int task = RaTaskOf(sim, ia, t is Terrain || BuFlat(goal, t.Position) <= kRuGoalSlack, false);
            return task == ReachAssistCore.kTaskOther ? null : RaPolicy(task);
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
                int task = RaTaskOf(sim, ia, own, true);
                if (task == ReachAssistCore.kTaskOther) return null;
                ReachPolicy p = RaPolicy(task);
                int[] c = PatchCounters();
                RaN(p, kRaCases, kCaCases);
                RaCountTask(task);
                int d = RaScope(sim, p);
                if (d == HhSharedCore.kWould) { RaN(p, kRaWould, kCaWould); return null; }
                if (d != HhSharedCore.kGo) { RaN(p, kRaExempt, kCaExempt); return null; }
                if (RaCooling(sim, obj.Position)) { RaN(p, kRaCooling, kCaCooling); return null; }
                RaN(p, kRaSlot, kCaSlot);
                if (p.Strict && HhPlayerOrder(ia)) c[kCaOrder]++;
                p.SnapMax = ReachAssistCore.kSnapSlot;
                RaLine(BuWho(sim) + " " + sim.FullName + ", " + ia.GetType().Name + " -> " + obj.GetType().Name + " 0x" + obj.ObjectId.Value.ToString("X") + " (" + RaTaskName(task) + ", slot): blockeduse's steps");
                return p;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { RaError(3, e); return null; }
        }

        // From BuApproach for an assisted slot case: the step's counters, the cooldown of a kept case.
        static void RaSlotStep(Sim sim, GameObject obj, int buStep, bool faded, ReachPolicy p)
        {
            if (buStep == BlockedUseCore.kClip) RaN(p, kRaClip, kCaClip);
            else if (buStep == BlockedUseCore.kSnap) RaN(p, faded ? kRaSnap : kRaSnapUnseen, faded ? kCaSnap : kCaSnapUnseen);
            else { RaN(p, kRaKept, kCaKept); RaCoolSet(sim, obj.Position); }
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
            return "reachassist: cases " + c[kRaCases] + " (fire " + c[kRaFire] + ", food " + c[kRaFood] + ", kitchen " + c[kRaKitchen] + ", carry " + c[kRaCarry] + "; slot routes " + c[kRaSlot]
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
    }
}
