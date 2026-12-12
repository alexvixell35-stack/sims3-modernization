using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // standwaitdead / standwaitdeadhh (docs/686 §7b, default off). Behaviour fix: the obstacle stand-and-wait keeps a Sim
    // standing for the game's whole 20 sim-min wait on an answer that no waiting can change.
    //
    // [verified, decompiled; StandWait.cs has the wait] Each cycle replans the interrupted route with "blocked by people"
    // and, while that fails, answers "keep waiting" until the timeout fails the route. The wait is for Sims in the way.
    // Two answers are not about Sims: "no destination" (FailedBecauseNoDestinationSpecified) and "no path" with no blocker
    // named. Logs (IP soaks s2781-s2784): an unseen townie 1 m from its goal, whose unseenrelax plan without people failed
    // NoPath / blocker None in every cycle, stood 20.8 sim-min with ten ~300 ms replans; a birthday guest and a GoHere in
    // the same room stood 21.6 sim-min on NoDestinationSpecified.
    //
    // Fix (rules in StandWaitDeadCore): such an answer counts as final once a plan without people failed the same way in
    // this wait (unseenrelax's own plan, standwaitfix's pass plan, or else one people-free plan of ours, once per wait;
    // when that one finds a way the wait is the game's again). After kStandWaitDeadCycles such cycles in a row the wait
    // ends as the game's timeout ends it: the handler answers "stop" without electing an exit, the route fails the game's
    // way and the interaction takes its own failure branch. A player's order ends the same way (EA's failure, sooner);
    // nothing is redirected. An unseen townie with a goal is clipped there instead when the grace (kClipGraceMinutes) has
    // passed, no Sim stands on the goal, no crib is there, no player-set door lock closes its room or refused it in the plan and no privacy situation of the
    // goal room holds for it: a snap when the goal
    // is on its lot and level, routable and within StandWaitDeadCore.kSnapMax (the route is then planned once more from
    // the goal), else a walk through objects that does not end on a Sim (else it fails as above). A baby or toddler as the target (cribwait's case) keeps
    // the game's wait.
    //
    // Scope: standwaitdead covers Sims the player does not control; household and selected Sims need standwaitdeadhh as
    // well (acts only with standwaitdead). Off = compare mode (counts what it would do). Counters 8740-8750. Check:
    // StandWaitDeadCheck.
    public static partial class Fixes
    {
        const int kSwdCycles = 8740, kSwdWaits = 8741, kSwdEnded = 8742, kSwdClipped = 8743, kSwdWould = 8744, kSwdWouldProbe = 8745,
            kSwdExempt = 8746, kSwdProbes = 8747, kSwdProbeOpen = 8748, kSwdHeld = 8749, kSwdErrors = 8750;
        const int kSwdUrxMaxAgeMs = 1000;  // the replan runs synchronously inside the cycle handler, just before SwfCycle

        // unseenrelax (RouteBackoff.cs UrxAfter): the last plan without people that failed, per Sim (one entry, the newest)
        static ulong sSwdUrxSim;
        static int sSwdUrxTick, sSwdUrxAns;
        static string sSwdLast = "";

        internal static void SwdUrxFailed(ulong simId, RoutePlanResult r)
        {
            sSwdUrxSim = simId;
            sSwdUrxTick = System.Environment.TickCount;
            sSwdUrxAns = SwdAnswer(r);
        }

        static int SwdAnswer(RoutePlanResult r)
        {
            return StandWaitDeadCore.Answer(r.mType == RoutePlanResultType.FailedBecauseNoDestinationSpecified,
                r.mType == RoutePlanResultType.FailedBecauseNoPathToDestination, r.mBlockerType == RouteBlockerType.None);
        }

        // cribwait's case (docs/703): the walk is to a baby or toddler, or to a crib or high chair it sits in
        static bool SwdHeld(InteractionInstance ia)
        {
            if (ia == null || ia.Target == null) return false;
            Sim t = ia.Target as Sim;
            if (t != null) return t.SimDescription != null && t.SimDescription.ToddlerOrBelow;
            string n = ia.Target.GetType().Name;
            return n.IndexOf("Crib", StringComparison.Ordinal) >= 0 || n.IndexOf("HighChair", StringComparison.Ordinal) >= 0;
        }

        // A blocked cycle that StandWait.cs did not end or yield. 0 = keep waiting, 1 = end (route fails), 2 = clipped (follow the new plan).
        static int SwdCycle(SwfState st, Sim sim, Route path, RoutePlanResult res, int[] c)
        {
            try
            {
                int ans = SwdAnswer(res);
                if (ans == StandWaitDeadCore.kAnsOther) { st.DeadRun = 0; return 0; }
                st.DeadRun++; st.Dead++;
                c[kSwdCycles]++;
                if (st.Dead == 1) c[kSwdWaits]++;
                st.DeadText = StandWaitDeadCore.kAnsNames[ans];
                ulong id = sim.ObjectId.Value;
                if (!st.DeadConfirmed && sSwdUrxSim == id && sSwdUrxAns != StandWaitDeadCore.kAnsOther
                    && unchecked(System.Environment.TickCount - sSwdUrxTick) <= kSwdUrxMaxAgeMs) { st.DeadConfirmed = true; st.DeadBy = "unseenrelax"; }
                if (!st.DeadConfirmed && st.FreeDeadCycle == st.Blocked) { st.DeadConfirmed = true; st.DeadBy = "pass plan"; }
                InteractionInstance ia = sim.InteractionQueue != null ? (sim.InteractionQueue.GetCurrentInteraction() ?? sim.InteractionQueue.GetHeadInteraction()) : null;
                bool fixOn = ShortcutOn("standwaitdead");
                bool inScope = SwfInScope(sim, ShortcutOn("standwaitdeadhh"));
                int d = StandWaitDeadCore.Decide(ans, st.DeadRun, Instantiator.kStandWaitDeadCycles, st.DeadConfirmed, st.DeadProbed, SwdHeld(ia), fixOn, inScope);
                if (d == StandWaitDeadCore.kProbe)
                {
                    if (!StandWaitCore.MayPlan(st.PlannedCycle, st.Cycles)) return 0;  // one plan per cycle: the probe waits a cycle
                    st.PlannedCycle = st.Cycles;
                    st.DeadProbed = true;
                    c[kSwdProbes]++;
                    RoutePlanResult pr;
                    path.SetOption(Route.RouteOption.BlockedByPeople, false);
                    try { pr = path.Replan(); }
                    finally { path.SetOption(Route.RouteOption.BlockedByPeople, true); }
                    if (pr.Succeeded())
                    {
                        // people are what blocks it: put the plan back as the game had it (with people) and keep its wait
                        c[kSwdProbeOpen]++;
                        st.DeadBy = "probe found a way without people";
                        path.Replan();
                        return 0;
                    }
                    if (SwdAnswer(pr) == StandWaitDeadCore.kAnsOther) { st.DeadBy = "probe " + pr.mType; return 0; }
                    st.DeadConfirmed = true; st.DeadBy = "probe";
                    d = StandWaitDeadCore.kEnd;
                }
                switch (d)
                {
                    case StandWaitDeadCore.kHeld: if (!st.DeadHeld) { st.DeadHeld = true; c[kSwdHeld]++; } return 0;
                    case StandWaitDeadCore.kWould: if (st.DeadWould == 0) { st.DeadWould = st.Blocked; c[kSwdWould]++; } return 0;
                    case StandWaitDeadCore.kWouldProbe: if (st.DeadWould == 0) { st.DeadWould = -st.Blocked; c[kSwdWouldProbe]++; } return 0;
                    case StandWaitDeadCore.kExempt: if (!st.DeadExempt) { st.DeadExempt = true; c[kSwdExempt]++; } return 0;
                    case StandWaitDeadCore.kEnd: break;
                    default: return 0;
                }
                st.DeadCycle = st.Blocked;
                if (ans == StandWaitDeadCore.kAnsNoPath && SwdClip(st, sim, path, ia, c)) return 2;  // no destination: no goal to clip to
                if (st.DeadDefer) { st.DeadDefer = false; return 0; }  // the clip's plan waits a cycle (one plan per cycle)
                if (st.DeadEnd == 0) st.DeadEnd = StandWaitDeadCore.kEndByDead;
                c[kSwdEnded]++;
                return 1;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSwdErrors]++; }
            return 0;
        }

        // An unseen townie with a goal: clip there after the grace, then plan once more from the goal.
        static bool SwdClip(SwfState st, Sim sim, Route path, InteractionInstance ia, int[] c)
        {
            Vector3 goal = path.GetApproximateOriginalDestination();
            bool hasGoal = goal != Vector3.Invalid && goal != Vector3.Origin;
            bool unseen = LaneSnapUnseen(sim) && !(hasGoal && HhSnapSeen(sim, goal));
            bool order = ia != null && !ia.Autonomous;
            if (!StandWaitDeadCore.Clip(true, unseen, order, hasGoal, SimClock.ElapsedTime(TimeUnit.Minutes, st.Start), HhGraceMin(sim), false, false, false)) return false;
            bool onSim = false, crib = false;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(goal, kSwfSelfRadius)) if (s != sim) onSim = true;
            crib = SwfCribNear(goal);
            // slotwait (docs/703 §8), off by default: a slot route ends ~1 m from the object's centre; off = the goal alone, as before
            Vector3 end = SlotWaitCore.CheckEnd(ShortcutOn("slotwait"), SwfInScope(sim, ShortcutOn("slotwaithh"))) ? SlwRouteEnd(sim, path) : goal;
            if (end != goal && end != Vector3.Invalid && end != Vector3.Origin)
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(end, kSwfSelfRadius)) if (s != sim) onSim = true;
                crib |= SwfCribNear(end);
            }
            bool locked = false;
            LotLocation loc = LotLocation.Invalid;
            Lot lot = LotManager.GetLot(World.GetLotLocation(goal, ref loc));
            // review r6 F2: the goal room's own doors are not the whole way. Also closed: a door that refused this Sim in the
            // last plan (EA's list, any door on the way) and a privacy situation of the goal room that holds for this Sim.
            int planLocked = sim.SimRoutingComponent != null && sim.SimRoutingComponent.LockedDoorsDuringPlan != null ? sim.SimRoutingComponent.LockedDoorsDuringPlan.Count : 0;
            int all = 0, locking = 0;
            string who = "";
            if (lot != null && loc != LotLocation.Invalid)
            {
                locked = HhDoorLockedAgainst(sim, lot, loc.mRoom);
                SwlRoom(sim, lot, loc.mRoom, true, ref all, ref locking, ref who);
            }
            bool roomLocked = locked;
            locked = StandWaitDeadCore.Closed(roomLocked, planLocked, locking);
            if (!StandWaitDeadCore.Clip(true, unseen, order, hasGoal, SimClock.ElapsedTime(TimeUnit.Minutes, st.Start), HhGraceMin(sim), onSim, crib, locked))
            {
                st.DeadBy += onSim ? ", goal taken by a Sim" : crib ? ", crib at the goal" : roomLocked ? ", goal behind a player's door lock"
                    : planLocked > 0 ? ", a locked door on the way (" + planLocked + ")" : ", privacy at the goal (" + who + ")";
                return false;
            }
            if (!StandWaitCore.MayPlan(st.PlannedCycle, st.Cycles)) { st.DeadDefer = true; return false; }  // gates passed; plan next cycle
            st.PlannedCycle = st.Cycles;
            // The snap is a short step only (review r6 F1): the goal on the Sim's lot and level, routable for it and within
            // kSnapMax. Any other goal gets a walk through objects (walls, doors and Sims still count) or the game's end.
            bool here = lot != null && loc != LotLocation.Invalid && sim.LotCurrent == lot && loc.mLevel == sim.Level;
            bool routable = here && sim.CreateRoute().IsPointRoutable(goal);
            float dist = (goal - sim.Position).Length();
            if (StandWaitDeadCore.Move(here, routable, dist, false, false) != StandWaitDeadCore.kMoveSnap)
            {
                path.SetOption(Route.RouteOption.PassThroughObjects, true);
                RoutePlanResult wr = path.Replan();
                bool planned = wr.Succeeded(), endOnSim = false;
                // a door that refused this Sim in the walk's own plan: no walk (the plan must not go round a player's lock)
                if (planned && sim.SimRoutingComponent != null && sim.SimRoutingComponent.LockedDoorsDuringPlan != null
                    && StandWaitDeadCore.Closed(false, sim.SimRoutingComponent.LockedDoorsDuringPlan.Count, 0)) planned = false;
                if (planned)
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(wr.mDestination, kSwfSelfRadius))
                        if (s != null && s != sim && !s.HasBeenDestroyed) { endOnSim = true; break; }
                if (StandWaitDeadCore.Move(here, routable, dist, planned, endOnSim) != StandWaitDeadCore.kMoveWalk)
                {
                    path.SetOption(Route.RouteOption.PassThroughObjects, false);
                    st.DeadBy += endOnSim ? ", walk through objects ends on a Sim" : ", goal out of snap range and no walk through objects";
                    return false;  // the failed plan stays: the route fails the game's way (SwdCycle counts the end)
                }
                st.DeadBy += ", walked through objects";
                st.DeadEnd = StandWaitDeadCore.kEndByClip;
                c[kSwdClipped]++;
                sSwfReturn.SetValue(st.Action, RouteAction.ActionResult.ContinueAndFollowPath);
                sSwfElected.SetValue(st.Action, true);
                return true;
            }
            HhSnap(sim, goal, Vector3.Invalid, false, false);
            st.DeadEnd = StandWaitDeadCore.kEndByClip;
            c[kSwdClipped]++;
            if (!path.Replan().Succeeded()) return false;  // at the goal; the route fails the game's way (SwdCycle counts the end)
            sSwfReturn.SetValue(st.Action, RouteAction.ActionResult.ContinueAndFollowPath);
            sSwfElected.SetValue(st.Action, true);
            return true;
        }

        // The dead part of a wait's standwait: line.
        static string SwdEnd(SwfState st)
        {
            if (st.Dead == 0) return "";
            string did = st.DeadEnd > 0 ? StandWaitDeadCore.kEndNames[st.DeadEnd] + " cycle " + st.DeadCycle
                : st.DeadHeld ? "kept (baby or toddler target, cribwait's case)"
                : st.DeadExempt ? "exempt (household)"
                : st.DeadWould > 0 ? "would end cycle " + st.DeadWould
                : st.DeadWould < 0 ? "would plan without people cycle " + (-st.DeadWould)
                : "kept";
            sSwdLast = "dead " + st.DeadText + ": " + st.Dead + " cycles" + (st.DeadBy.Length > 0 ? " (" + st.DeadBy + ")" : "") + ", " + did;
            return ", " + sSwdLast;
        }

        // StandWaitDeadCheck run: the rules with controls (read-only). StandWaitDeadCheck result: the counters.
        public static object StandWaitDeadCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "standwaitdead: dead cycles " + c[kSwdCycles] + " in " + c[kSwdWaits] + " waits; on: ended " + c[kSwdEnded] + ", clipped " + c[kSwdClipped]
                + ", people-free plans " + c[kSwdProbes] + " (found a way " + c[kSwdProbeOpen] + "), exempt " + c[kSwdExempt] + "; off: would end " + c[kSwdWould]
                + ", would plan " + c[kSwdWouldProbe] + "; held targets kept " + c[kSwdHeld] + ", errors " + c[kSwdErrors] + "; after " + Instantiator.kStandWaitDeadCycles
                + " cycles; " + GlMembers(sSwfMissing) + (sSwdLast.Length > 0 ? "; last: " + sSwdLast : "");
            if (what == "result") return counters;
            if (what != "run") return "standwaitdead <run|result>";
            bool on = ShortcutOn("standwaitdead"), hh = ShortcutOn("standwaitdeadhh");
            int n = Instantiator.kStandWaitDeadCycles, nd = StandWaitDeadCore.kAnsNoDest, np = StandWaitDeadCore.kAnsNoPath;
            bool ansOk = StandWaitDeadCore.Answer(true, false, true) == nd && StandWaitDeadCore.Answer(false, true, true) == np
                && StandWaitDeadCore.Answer(false, true, false) == StandWaitDeadCore.kAnsOther;
            bool fixedNow = n > 0 && StandWaitDeadCore.Decide(nd, n, n, true, false, false, on, true) == StandWaitDeadCore.kEnd;
            bool ctlEarly = n <= 1 || StandWaitDeadCore.Decide(np, n - 1, n, true, false, false, true, true) == StandWaitDeadCore.kKeep;
            bool ctlSim = StandWaitDeadCore.Decide(StandWaitDeadCore.kAnsOther, 99, n, true, false, false, true, true) == StandWaitDeadCore.kKeep;
            bool ctlProbe = StandWaitDeadCore.Decide(np, n, n, false, false, false, true, true) == StandWaitDeadCore.kProbe
                && StandWaitDeadCore.Decide(np, n, n, false, true, false, true, true) == StandWaitDeadCore.kKeep;
            bool ctlHeld = StandWaitDeadCore.Decide(nd, n, n, true, false, true, true, true) == StandWaitDeadCore.kHeld;
            bool ctlScope = StandWaitDeadCore.Decide(nd, n, n, true, false, false, true, false) == StandWaitDeadCore.kExempt;
            bool ctlOff = StandWaitDeadCore.Decide(nd, n, n, true, false, false, false, true) == StandWaitDeadCore.kWould;
            bool clipOk = StandWaitDeadCore.Clip(true, true, false, true, 3f, 2.5f, false, false, false);
            bool ctlClip = !StandWaitDeadCore.Clip(true, false, false, true, 3f, 2.5f, false, false, false) && !StandWaitDeadCore.Clip(true, true, true, true, 3f, 2.5f, false, false, false)
                && !StandWaitDeadCore.Clip(true, true, false, true, 1f, 2.5f, false, false, false) && !StandWaitDeadCore.Clip(true, true, false, true, 3f, 2.5f, true, false, false)
                && !StandWaitDeadCore.Clip(true, true, false, true, 3f, 2.5f, false, true, false) && !StandWaitDeadCore.Clip(true, true, false, true, 3f, 2.5f, false, false, true)
                && !StandWaitDeadCore.Clip(true, true, false, false, 3f, 2.5f, false, false, false);
            float sm = StandWaitDeadCore.kSnapMax;
            bool ctlMove = StandWaitDeadCore.Move(true, true, sm, false, false) == StandWaitDeadCore.kMoveSnap
                && StandWaitDeadCore.Move(false, true, 1f, false, false) == StandWaitDeadCore.kMoveNone && StandWaitDeadCore.Move(true, false, 1f, false, false) == StandWaitDeadCore.kMoveNone
                && StandWaitDeadCore.Move(true, true, sm + 0.1f, false, false) == StandWaitDeadCore.kMoveNone && StandWaitDeadCore.Move(true, true, sm + 0.1f, true, false) == StandWaitDeadCore.kMoveWalk
                && StandWaitDeadCore.Move(false, false, 50f, true, true) == StandWaitDeadCore.kMoveNone;
            bool ctlClosed = !StandWaitDeadCore.Closed(false, 0, 0) && StandWaitDeadCore.Closed(true, 0, 0) && StandWaitDeadCore.Closed(false, 1, 0) && StandWaitDeadCore.Closed(false, 0, 1);
            bool controls = ctlClosed && ansOk && ctlOff && ctlEarly && ctlSim && ctlProbe && ctlHeld && ctlScope && clipOk && ctlClip && ctlMove;
            return "standwaitdead check (switch " + (on ? "on" : "off") + ", household " + (hh ? "on" : "off") + "): dead wait ends in cycle " + n + "=" + fixedNow
                + "; control: answers=" + ansOk + ", off counts it=" + ctlOff + ", an earlier cycle waits=" + ctlEarly + ", a Sim blocker waits=" + ctlSim
                + ", unconfirmed plans once without people=" + ctlProbe + ", baby/toddler target kept=" + ctlHeld + ", household without its switch exempt=" + ctlScope
                + ", unseen clip=" + clipOk + ", no clip for seen/order/grace/Sim/crib/lock/no goal=" + ctlClip + ", snap only near on the lot and level, else a walk=" + ctlMove + ", closed by a room lock / a locked door in the plan / privacy=" + ctlClosed + "; controls ok=" + controls
                + "; verdict: " + GlVerdict(on, fixedNow, controls, sSwfMissing.Length == 0) + "; " + counters;
        }
    }
}
