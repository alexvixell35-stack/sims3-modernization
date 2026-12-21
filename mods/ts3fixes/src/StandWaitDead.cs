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
    // passed, no Sim stands on the goal, no crib is there and no player-set door lock closes its room; the route is then
    // planned once more from the goal (else it fails as above). A baby or toddler as the target (cribwait's case) keeps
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
            if (!StandWaitDeadCore.Clip(true, unseen, order, hasGoal, SimClock.ElapsedTime(TimeUnit.Minutes, st.Start), Instantiator.kClipGraceMinutes, false, false, false)) return false;
            bool onSim = false, crib = false;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(goal, kSwfSelfRadius)) if (s != sim) onSim = true;
            foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>(goal, 1f))
                if (o != null && o.GetType().Name.IndexOf("Crib", StringComparison.Ordinal) >= 0) crib = true;
            bool locked = false;
            LotLocation loc = LotLocation.Invalid;
            Lot lot = LotManager.GetLot(World.GetLotLocation(goal, ref loc));
            if (lot != null && loc != LotLocation.Invalid) locked = HhDoorLockedAgainst(sim, lot, loc.mRoom);
            if (!StandWaitDeadCore.Clip(true, unseen, order, hasGoal, SimClock.ElapsedTime(TimeUnit.Minutes, st.Start), Instantiator.kClipGraceMinutes, onSim, crib, locked))
            {
                st.DeadBy += onSim ? ", goal taken by a Sim" : crib ? ", crib at the goal" : ", goal behind a player's door lock";
                return false;
            }
            HhSnap(sim, goal, Vector3.Invalid, false, false);
            st.DeadEnd = StandWaitDeadCore.kEndByClip;
            c[kSwdClipped]++;
            if (!path.Replan().Succeeded()) return false;  // at the goal; the route fails the game's way (SwdCycle counts the end)
            sSwfReturn.SetValue(st.Action, RouteAction.ActionResult.ContinueAndFollowPath);
            sSwfElected.SetValue(st.Action, true);
            return true;
        }

        // Forced repro aid (standwaitdead-force): the fix's blocked-cycle step (SwdCycle, the step StandWait.cs runs after the
        // game's cycle handler) on a real route of a real Sim whose plan answers "no destination". The route is the game's
        // (Sim.CreateRoute, Route.Plan / Replan with "blocked by people" as the stand-and-wait plans); only the game's own
        // wait loop is not entered (that needs an obstacle wait on its own). Off: every cycle keeps waiting, as the game's
        // handler does until its 20 sim-min timeout (BROKEN). On: the wait ends in cycle kStandWaitDeadCycles after one plan
        // without people failed the same way (FIXED). who = "npc" (any townie with a route) or "household" (the active Sim).
        static string SwdForce(string who)
        {
            Sim sim = null;
            if (who == "household") sim = Sims3.Gameplay.Actors.Sim.ActiveActor;
            else if (who == "npc")
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.SimRoutingComponent != null && !IsPlayerSim(s) && s.SimDescription != null && !s.SimDescription.ToddlerOrBelow) { sim = s; break; }
            if (sim == null) throw new InvalidOperationException("standwaitdead force: no " + who + " Sim with a route");
            int[] c = PatchCounters();
            int ended0 = c[kSwdEnded], would0 = c[kSwdWould] + c[kSwdWouldProbe], exempt0 = c[kSwdExempt], err0 = c[kSwdErrors];
            Route r = sim.CreateRoute();
            r.SetOption(Route.RouteOption.BlockedByPeople, true);
            RoutePlanResult res = r.Plan();  // no destination set
            if (SwdAnswer(res) == StandWaitDeadCore.kAnsOther)
                throw new InvalidOperationException("standwaitdead force: the plan without a destination answered " + res.mType + " blocker " + res.mBlockerType + ", not a dead answer");
            SwfState st = new SwfState();
            st.Action = new object();
            st.Start = SimClock.CurrentTime();
            int cycles = Instantiator.kStandWaitDeadCycles + 2, endedAt = 0;
            string seen = res.mType + " blocker " + res.mBlockerType;
            for (int i = 1; i <= cycles && endedAt == 0; i++)
            {
                st.Cycles++; st.Blocked++; st.RunBlocked++;
                res = r.Replan();  // the stand-and-wait's replan, with people
                if (SwdCycle(st, sim, r, res, c) != 0) endedAt = i;
            }
            bool on = ShortcutOn("standwaitdead"), hh = ShortcutOn("standwaitdeadhh");
            int dEnd = c[kSwdEnded] - ended0, dWould = c[kSwdWould] + c[kSwdWouldProbe] - would0, dEx = c[kSwdExempt] - exempt0, dErr = c[kSwdErrors] - err0;
            string verdict = endedAt > 0 && dEnd > 0 ? "FIXED" : endedAt == 0 && (dWould > 0 || dEx > 0) ? "BROKEN" : "NOBUG";
            return "standwaitdead force (switch " + (on ? "on" : "off") + ", hh " + (hh ? "on" : "off") + "): " + sim.FullName + " (" + who + "), replan " + seen
                + ", " + st.Dead + " dead cycles, " + (endedAt > 0 ? "wait ended in cycle " + endedAt : "still waiting after " + cycles + " cycles (the game's wait)")
                + (st.DeadBy.Length > 0 ? " (" + st.DeadBy + ")" : "") + "; would +" + dWould + ", ended +" + dEnd + ", exempt +" + dEx + ", errors +" + dErr + "; verdict: " + verdict;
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
            if (what == "result")
            {
                // one log line per ask (queue logRequire reads ts3native.log): would = a dead wait seen with the switch off (the game's
                // wait ran on; 8744 confirmed, 8745 not yet planned without people), fixed = waits ended or clipped, errors
                string line = "standwaitdead result (switch " + (ShortcutOn("standwaitdead") ? "on" : "off") + "): would " + kSwdWould + "=" + c[kSwdWould]
                    + ", would plan " + kSwdWouldProbe + "=" + c[kSwdWouldProbe] + ", fixed " + kSwdEnded + "=" + c[kSwdEnded] + ", clipped " + kSwdClipped + "=" + c[kSwdClipped]
                    + ", errors " + kSwdErrors + "=" + c[kSwdErrors] + ", exempt " + kSwdExempt + "=" + c[kSwdExempt] + "; hh " + (ShortcutOn("standwaitdeadhh") ? "on" : "off");
                DiagLine(line);
                return line + "; " + counters;
            }
            if (what != null && what.StartsWith("force:")) return SwdForce(what.Substring(6));
            if (what != "run") return "standwaitdead <run|result|force:npc|force:household>";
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
            bool controls = ansOk && ctlOff && ctlEarly && ctlSim && ctlProbe && ctlHeld && ctlScope && clipOk && ctlClip;
            return "standwaitdead check (switch " + (on ? "on" : "off") + ", household " + (hh ? "on" : "off") + "): dead wait ends in cycle " + n + "=" + fixedNow
                + "; control: answers=" + ansOk + ", off counts it=" + ctlOff + ", an earlier cycle waits=" + ctlEarly + ", a Sim blocker waits=" + ctlSim
                + ", unconfirmed plans once without people=" + ctlProbe + ", baby/toddler target kept=" + ctlHeld + ", household without its switch exempt=" + ctlScope
                + ", unseen clip=" + clipOk + ", no clip for seen/order/grace/Sim/crib/lock/no goal=" + ctlClip + "; controls ok=" + controls
                + "; verdict: " + GlVerdict(on, fixedNow, controls, sSwfMissing.Length == 0) + "; " + counters;
        }
    }
}
