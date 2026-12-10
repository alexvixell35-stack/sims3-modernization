using System;
using Sims3.Gameplay.Actors;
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
    // first >= 3 s ago (the unseen grace), within 10 real minutes, no plan succeeded in between. Then that plan is
    // treated as a cut one: the same recovery, with all its gates (unseen tier, ghost guard, async start, same flood
    // component). Nothing new can move a Sim: no extra plan, no teleport of its own, the recovery refuses = the
    // failure stands as before.
    // Scope: only plans UfPlanBody marked, i.e. why 0 (unseen NPC; household, selected, unknown scope, on screen,
    // active lot never reach it), own task, Route.Plan (kind 0). Off = compare mode: the rule runs and counts "would".
    // Counters [8840] no-path plans noted, [8841] strand verdicts, [8842] would (switch off), [8843] recovered,
    // [8844] recovery refused, [8845] streak restarted (moved / window), [8846] cleared by a success, [8847] table full (cleared),
    // [8848] errors, [8849] lines. Check: tools/selftest/strandrefail.
    public static partial class Fixes
    {
        static readonly StrandRefailCore sSrf = new StrandRefailCore();
        const int kSrfNoted = 8840, kSrfStrand = 8841, kSrfWould = 8842, kSrfPlaced = 8843, kSrfRefused = 8844,
            kSrfMoved = 8845, kSrfCleared = 8846, kSrfFull = 8847, kSrfErr = 8848, kSrfLines = 8849;

        public partial class RouteBackoffHook
        {
            // from UfPlan after a marked kind-0 plan that was not cut; r is replaced only by a recovery's plan
            void SrfPlan(Sim sim, Vector3 dest, ref RoutePlanResult r)
            {
                int[] c = PatchCounters();
                try
                {
                    if (Simulator.CurrentTask != sim.ObjectId) return;
                    bool ok = r.mType == RoutePlanResultType.Succeeded;
                    Vector3 s = sim.Position;
                    int v = sSrf.Note(sim.ObjectId.Value, ok, (int)r.mType, s.x, s.y, s.z, dest.x, dest.y, dest.z, System.Environment.TickCount);
                    if (v == StrandRefailCore.kCleared) { c[kSrfCleared]++; return; }
                    if (v == StrandRefailCore.kFull) { c[kSrfFull]++; return; }
                    if (v == StrandRefailCore.kNone) return;
                    c[kSrfNoted]++;
                    if (v == StrandRefailCore.kMoved) c[kSrfMoved]++;
                    if (v != StrandRefailCore.kStrand) return;
                    c[kSrfStrand]++;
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
                    sSrf.Forget(sim.ObjectId.Value);  // one verdict per streak; a new streak needs kGoals new failures
                    if (c[kSrfLines] < 200)
                    {
                        c[kSrfLines]++;
                        DiagLine("strandrefail: " + sim.FullName + ", no path to " + StrandRefailCore.kGoals + " goals from " + V(s) + ", "
                            + (!on ? "would recover (switch off)" : placed ? "recovered, plan from the new spot " + r.mType : "recovery refused, failure stands"));
                    }
                }
                catch (Exception) { c[kSrfErr]++; }
            }
        }
    }
}
