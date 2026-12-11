using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // strandrefail (tuning kStrandRefail, default off; built from code 2026-12-10, not yet run in game).
    // Player log 12-10 (lead 1210c #6): townie Bret Redman, 90 failed routes in one session, every one
    // FailedBecauseNoPathToDestination, to many different goals (VisitCommunityLot on 6+ lots, Theatre, City Hall,
    // Bookstore, Grocery). The goals differ, so the START was the problem. 54 of the plans ran while he was unseen;
    // the unseen fallback marked them, but each failed quickly (under the cut deadline), and only a CUT plan gets the
    // unseen recovery (UfCutRecover: ghost or hold-and-place, its tier, guard and flood-colour gates). The one plan
    // that did run into the deadline (AutonomouslyVisitHospital) was cut, recovered, and its retry succeeded; the
    // failures nearly stopped after it.
    // [verified, decompiled] EA's own answer to a Sim no plan works for is LotManager.RunStuckCheckHelper (armed at
    // the nightly lot update, plans to random points of the lot from the unchanged spot, resets the Sim the third
    // time), so a stranded NPC is meant to be moved, not to fail all day. For unseen Sims our unseenfbstuck defers that
    // check (UfStuckDefer), and autonomyfailcooldown / objfailmemo only stop one (definition, target) at a time.
    // Rule (StrandRefailCore): kGoals goals >= 8 m apart failed with no path from one spot the Sim did not leave, the
    // first >= 3 s ago (the unseen grace), within 10 real minutes, no plan to a goal >= 8 m from that spot succeeded in between
    // (EA's route-failure walk to the blocker or turn in place succeeds inside a trap; StrandRefailCore.kMoveM). Then that plan is
    // treated as a cut one: the same recovery, with all its gates (unseen tier, ghost guard, async start, same flood
    // component). Nothing new can move a Sim: no extra plan, no teleport of its own, the recovery refuses = the
    // failure stands as before.
    // Scope: only plans UfPlanBody marked, i.e. why 0 (unseen NPC; household, selected, unknown scope, on screen,
    // active lot never reach it), own task, Route.Plan (kind 0). Off = compare mode: the rule runs and counts "would".
    // Counters [8840] no-path plans noted, [8841] strand verdicts, [8842] would (switch off), [8843] recovered,
    // [8844] recovery refused, [8845] streak restarted (moved / window), [8846] cleared by a success, [8847] table full (cleared),
    // [8848] errors, [8849] lines ([8845]-[8847] and [8849] count both scopes since the seen arm). Check: tools/selftest/strandrefail.
    //
    // Seen arm (2026-12-10, built from code, not yet run in game; docs/202 §3.11). Player log 12-10: townie Kelvin Burnette, 123
    // failed plan jobs in about 2 sim-hours (GoHome 97, Diner 16, VisitCommunityLot 10), all NoPathToDestination, standing in a
    // room behind two doors locked to him (he came in by a ladder). His ufplan why was 6 (kNearViewers), so the unseen scope
    // above never saw him; autonomyfailcooldown / objfailmemo stopped the autonomous offers, but GoHome is pushed outside
    // autonomy. Plans of a known NPC the player sees (StrandRefailCore.SeenScope: why 4, 5, 6, 8; UfPlanBody hands the why
    // over in UfLast.SrfSeen, UfPlan calls SrfSeenPlan after the plan) feed the same streak table. A seen verdict never moves
    // the Sim and never touches the plan: it arms EA's own detector for him now instead of at the next nightly lot update,
    // LotManager.RunStuckCheckHelper.Init(sim) [verified, decompiled]. EA then, in its own alarm 20-60 sim-minutes later,
    // gives up if he moved, is on the active household's lot or in a rabbit hole; else plans to Sim.kNumberOfPlanAttemptsForStuckSim
    // (10) random points of his lot, any success = not stuck; all failed = again 20-60 sim-minutes later, and the third failed
    // round resets him (SetObjectToReset -> Sim.DoReset -> AttemptToPutInSafeLocation: a spot from which EA's own
    // IsPointInLotSafelyRoutable reaches the lot edge with his door rights, else near the front door). That is EA's intent for
    // a Sim no plan works for; the bound for "stays seen" is EA's own (its alarm delays, its 3 rounds), no constant of ours.
    // If he becomes unseen first, his marked plans continue the streak and the unseen verdict above runs UfCutRecover with
    // all its gates (and unseenfbstuck defers EA's round while he is unseen). No door is unlocked or passed: EA's planner keeps
    // the locks, and the only move is EA's reset placement. Never household, selected or unknown-scope Sims (UfWhy 1-3 never
    // reaches SeenScope; IsPlayerSim checked again), pets, kHeld, kGoalHousehold, kBirth, or plans of another task.
    // EA's world-lot branch plans only for selectable Sims: a Sim on the world lot or the active household's lot is not armed.
    // Off = compare mode: counts "would". Locked-door evidence (both scopes, diagnosis only): at each verdict a room flood
    // from the Sim's room with his own rights (HiddenRoom.cs HrWalkOut) counts the doors locked to him (CommonDoor with a lock
    // type other than Anybody that answers DoorRestriction) and whether any way out is left; both go into the line.
    // Counters 6026-6035 (fixes-6026): [6026] seen no-path plans noted, [6027] seen strand verdicts, [6028] would (switch off),
    // [6029] EA stuck check armed, [6030] not armed: armed by us < 180 sim-minutes ago, [6031] not armed: EA's own early-return
    // case (world lot, active household's lot, rabbit hole) or no RunStuckCheckHelper.Init, [6032] verdicts (any scope) with a
    // door locked to him, [6033] verdicts with no way out on his rights, [6034] seen-arm errors, [6035] spare.
    public static partial class Fixes
    {
        static readonly StrandRefailCore sSrf = new StrandRefailCore();
        const int kSrfNoted = 8840, kSrfStrand = 8841, kSrfWould = 8842, kSrfPlaced = 8843, kSrfRefused = 8844,
            kSrfMoved = 8845, kSrfCleared = 8846, kSrfFull = 8847, kSrfErr = 8848, kSrfLines = 8849;
        const int kSrsNoted = 6026, kSrsStrand = 6027, kSrsWould = 6028, kSrsArmed = 6029, kSrsHeld = 6030, kSrsNoArm = 6031,
            kSrfLocked = 6032, kSrfNoWay = 6033, kSrsErr = 6034;
        const int kSrfMaxLines = 200;

        // one finished kind-0 plan of an NPC in either scope into the streak table; true = a strand verdict (row forgotten)
        static bool SrfNote(int[] c, Sim sim, Vector3 dest, RoutePlanResult r, int noted, int strand)
        {
            Vector3 s = sim.Position;
            int v = sSrf.Note(sim.ObjectId.Value, r.mType == RoutePlanResultType.Succeeded, (int)r.mType, s.x, s.y, s.z, dest.x, dest.y, dest.z, System.Environment.TickCount);
            if (v == StrandRefailCore.kCleared) { c[kSrfCleared]++; return false; }
            if (v == StrandRefailCore.kFull) { c[kSrfFull]++; return false; }
            if (v == StrandRefailCore.kNone) return false;
            c[noted]++;
            if (v == StrandRefailCore.kMoved) c[kSrfMoved]++;
            if (v != StrandRefailCore.kStrand) return false;
            c[strand]++;
            sSrf.Forget(sim.ObjectId.Value);  // one verdict per streak; a new streak needs kGoals new failures
            return true;
        }

        // locked-door evidence for the verdict line: the doors locked to him on a flood from his room with his own rights
        static string SrfDoors(int[] c, Sim sim)
        {
            Lot lot = sim.LotCurrent;
            if (lot == null || lot.IsWorldLot) return "world lot";
            Dictionary<ulong, bool> locked = new Dictionary<ulong, bool>();
            int rooms, room = sim.RoomId;
            bool? way = HrWalkOut(lot, room, delegate (IPortalConnectionObject p, int from, int to)
            {
                if (p.IsAllowedThrough(from, to, sim) == PortalRestriction.None) return true;
                CommonDoor d = p as CommonDoor;
                if (d != null && d.LockType != CommonDoor.tLock.Anybody) locked[d.ObjectId.Value] = true;
                return false;
            }, out rooms);
            if (locked.Count > 0) c[kSrfLocked]++;
            if (way == false) c[kSrfNoWay]++;
            return "room " + room + ", doors locked to him " + locked.Count + ", way out " + (way == null ? "unknown" : way.Value ? "yes" : "no");
        }

        static void SrfLine(int[] c, string text)
        {
            if (c[kSrfLines] >= kSrfMaxLines) return;
            c[kSrfLines]++;
            DiagLine(text);
        }

        // EA's LotManager.RunStuckCheckHelper.Init(Sim) (internal): looked up once
        static MethodInfo sSrsInit;
        static bool sSrsInitLooked;
        static MethodInfo SrsInit()
        {
            if (sSrsInitLooked) return sSrsInit;
            sSrsInitLooked = true;
            Type t = typeof(LotManager).GetNestedType("RunStuckCheckHelper", BindingFlags.NonPublic);
            sSrsInit = t == null ? null : t.GetMethod("Init", BindingFlags.Static | BindingFlags.NonPublic, null, new Type[] { typeof(Sim) }, null);
            return sSrsInit;
        }

        public partial class RouteBackoffHook
        {
            // from UfPlan after a marked kind-0 plan that was not cut; r is replaced only by a recovery's plan
            void SrfPlan(Sim sim, Vector3 dest, ref RoutePlanResult r)
            {
                int[] c = PatchCounters();
                try
                {
                    if (Simulator.CurrentTask != sim.ObjectId) return;
                    Vector3 s = sim.Position;
                    if (!SrfNote(c, sim, dest, r, kSrfNoted, kSrfStrand)) return;
                    string doors = SrfDoors(c, sim);  // before a recovery moves him
                    bool on = ShortcutOn("strandrefail");
                    if (!on) c[kSrfWould]++;
                    bool placed = false;
                    if (on && (ShortcutOn("unseenfbteleport") || ShortcutOn("unseenfbghost")) && UfWhy(sim) == 0)
                    {
                        RoutePlanResult tr;
                        sUfNotFail = false;
                        placed = UfCutRecover(sim, dest, out tr);
                        if (placed) r = tr;
                    }
                    if (on) c[placed ? kSrfPlaced : kSrfRefused]++;
                    SrfLine(c, "strandrefail: " + sim.FullName + ", no path to " + StrandRefailCore.kGoals + " goals from " + V(s) + ", " + doors + ", "
                        + (!on ? "would recover (switch off)" : placed ? "recovered, plan from the new spot " + r.mType : "recovery refused, failure stands"));
                }
                catch (ResetException) { throw; }  // the recovery plan sleeps on the route job: a reset must unwind the Sim's stack
                catch (Exception) { c[kSrfErr]++; }
            }

            // from UfPlan after any kind-0 plan of a seen NPC (why in StrandRefailCore.SeenScope); never changes the plan
            void SrfSeenPlan(Sim sim, int why, RoutePlanResult r)
            {
                int[] c = PatchCounters();
                try
                {
                    if (sim == null || Simulator.CurrentTask != sim.ObjectId || IsPlayerSim(sim)) return;
                    Vector3 s = sim.Position;
                    if (!SrfNote(c, sim, GetApproximateOriginalDestination(), r, kSrsNoted, kSrsStrand)) return;
                    bool on = ShortcutOn("strandrefail");
                    string what;
                    long nowMin = 0;
                    if (!on) { c[kSrsWould]++; what = "would arm EA's stuck check (switch off)"; }
                    else
                    {
                        Lot lot = sim.LotCurrent;
                        MethodInfo init = SrsInit();
                        // EA's own early returns (RunStuckCheck): the active household's lot, a rabbit hole; its world-lot branch plans for selectable Sims only
                        if (init == null || lot == null || lot.IsWorldLot || lot == Household.ActiveHouseholdLot || sim.SimInRabbitHolePosture)
                        { c[kSrsNoArm]++; what = init == null ? "no RunStuckCheckHelper.Init, nothing done" : "EA's stuck check does not look at him here, nothing done"; }
                        else if (!sSrf.CanArm(sim.ObjectId.Value, nowMin = (long)SimClock.ConvertFromTicks(SimClock.CurrentTicks, TimeUnit.Minutes)))
                        { c[kSrsHeld]++; what = "EA's stuck check armed by us < " + StrandRefailCore.kArmHoldMin + " sim-minutes ago, nothing done"; }
                        else
                        {
                            init.Invoke(null, new object[] { sim });
                            sSrf.MarkArmed(sim.ObjectId.Value, nowMin);  // the hold starts only once EA's check is armed
                            c[kSrsArmed]++;
                            what = "EA's stuck check armed (20-60 sim-minutes, reset on the 3rd failed round)";
                        }
                    }
                    string doors = SrfDoors(c, sim);
                    SrfLine(c, "strandrefail: " + sim.FullName + " seen (why " + why + "), no path to " + StrandRefailCore.kGoals + " goals from " + V(s) + ", " + doors + ", " + what);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSrsErr]++; }
            }
        }
    }
}
