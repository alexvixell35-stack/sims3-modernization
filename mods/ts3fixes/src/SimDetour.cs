using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // simdetour / simdetourhh / simdetourlog (docs/977 §3, default off). A Sim that meets a standing Sim takes a long way round.
    //
    // [verified, decompiled ObstacleEncounteredRouteInterruptAction.StandAndWaitCycleHandler] The obstacle wait replans its
    // route with "blocked by people" in its first cycle (cycle 0, no wait animation yet) and in every later one while Sims
    // stay in the way; when the plan succeeds with nothing in the way the Sim follows it at once. A Sim chatting in a
    // doorway or standing in a hall is a wall for that plan, so the walker goes out of the room and round through another
    // door, or round the house. The game's push does not move such a Sim: PushSimsStatic pushes only Sims with no
    // interaction, or whose interaction says it may be cancelled (IBePushedCanCancel: three objects in the whole game), and
    // never a Sim in a conversation.
    //
    // Fix, in the wait's cycle hook (StandWait.cs CycleHook), rules in SimDetourCore: when the game's replan ended the wait
    // with a route at least kSimDetourExtraM metres and kSimDetourRatio times longer than the route the Sim was on, that
    // route is planned again without people. If it is the same route and only Sims stand on it (none at its end), the Sim
    // keeps it and the wait goes on, held: the game's body (and its replan each cycle) is not run; each held cycle obeys a
    // push or cancel as the game does, pushes the pushable Sims in the way with the game's call, walks on when the way is
    // clear, hands back to the game's body when an object is in the way, and after the shared grace (kClipGraceMinutes,
    // 2-3 seconds) walks through the Sims with the game's ignore-obstacles timer (kSimPassMinutes). Otherwise the detour is
    // planned again and taken as the game chose it. No teleport; doors and their locks are planned as before (the kept
    // route is the one the game planned before the Sim stopped). Stairs and portals are not touched.
    //
    // Scope: simdetour = Sims the player does not control; simdetourhh = household and selected Sims. Off: long detours are
    // counted (6553), nothing changes. Counters 6550-6563.
    public static partial class Fixes
    {
        const int kSdtChecks = 6550, kSdtLong = 6551, kSdtHeld = 6552, kSdtWould = 6553, kSdtGrace = 6554, kSdtClear = 6555, kSdtExitEa = 6556,
            kSdtDrop = 6557, kSdtRefused = 6558, kSdtMetres = 6559, kSdtSkippedCycles = 6560, kSdtErrors = 6561, kSdtExempt = 6562, kSdtLines = 6563;
        const float kSdtEndRadius = 0.6f;  // the game's radius for a Sim at the route's end (DestinationObstructed)

        static float SdtRemaining(Route path)
        {
            try { return path != null && path.PlanResult.Succeeded() ? path.GetDistanceRemaining() : float.NaN; }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSdtErrors]++; return float.NaN; }
        }

        // Count what is on the route: Sims (toddler or older), other things, and Sims within kSdtEndRadius of its end.
        static void SdtObstacles(Sim sim, Route path, List<Sim> sims, out int others, out int atEnd)
        {
            others = 0; atEnd = 0;
            sims.Clear();
            ObjectGuid[] obs = path.FindObstaclesForSim(sim.Proxy);
            if (obs == null) return;
            Vector3 end = path.GetApproximateOriginalDestination();
            foreach (ObjectGuid g in obs)
            {
                GameObject o = g.ObjectFromId<GameObject>();
                if (o == null) { others++; continue; }
                Sim b = o as Sim;
                Stroller st = o as Stroller;
                if (b == null && st != null) { if (st.Parent == sim) continue; b = st.Parent; }
                if (b == sim) continue;
                if (b == null || b.SimDescription == null || !b.SimDescription.ToddlerOrAbove) { others++; continue; }
                if (!sims.Contains(b)) sims.Add(b);
                if (end != Vector3.Invalid && (b.Position - end).LengthSqr() < kSdtEndRadius * kSdtEndRadius) atEnd++;
            }
        }

        static int SdtScope(Sim sim) { return HhSharedCore.Scope(true, true, IsPlayerSim(sim), ShortcutOn("simdetour"), ShortcutOn("simdetourhh")); }

        // After the game's cycle body. d0 = the remaining distance before it (NaN = the plan had failed). keep = its answer.
        static bool SdtAfter(object action, Sim sim, Route path, float d0, bool keep)
        {
            if (keep || float.IsNaN(d0) || sim == null || path == null) return keep;
            int[] c = PatchCounters();
            try
            {
                if ((RouteAction.ActionResult)sSwfReturn.GetValue(action) != RouteAction.ActionResult.ContinueAndFollowPath) return keep;
                if (sim.SimRoutingComponent == null || sim.SimRoutingComponent.ShouldIgnoreAllObstacles) return keep;
                float d1 = SdtRemaining(path);
                c[kSdtChecks]++;
                if (!SimDetourCore.IsLong(d0, d1, Instantiator.kSimDetourRatio, Instantiator.kSimDetourExtraM)) return keep;
                c[kSdtLong]++;
                int s = SdtScope(sim);
                if (s == HhSharedCore.kExempt) { c[kSdtExempt]++; return keep; }
                SwfState st = SwfStateOf(sim, action);
                if (s != HhSharedCore.kGo) { c[kSdtWould]++; SdtLine(st, sim, "would hold", d0, d1, null); return keep; }

                // the route the Sim was on, planned again without people
                bool ok = false;
                float d2 = float.NaN;
                List<Sim> sims = new List<Sim>();
                int others = 0, atEnd = 0;
                path.SetOption(Route.RouteOption.BlockedByPeople, false);
                try
                {
                    ok = path.Replan().Succeeded();
                    if (ok) { d2 = SdtRemaining(path); SdtObstacles(sim, path, sims, out others, out atEnd); }
                }
                finally { path.SetOption(Route.RouteOption.BlockedByPeople, true); }  // the wait's own state (PerformAction puts back the caller's value)
                if (!ok || !SimDetourCore.SameRoute(d0, d2) || !SimDetourCore.MayHold(sims.Count, others, atEnd))
                {
                    // not a people-only way: the game's detour, planned again as the game planned it
                    c[kSdtRefused]++;
                    if (!path.Replan().Succeeded()) { sSwfElected.SetValue(action, false); return true; }  // failed now: the game's next cycle replans
                    return keep;
                }
                sSwfElected.SetValue(action, false);
                st.SdtHeld = true; st.SdtDirect = d2; st.SdtDetour = d1;
                st.SdtWho = "";
                for (int i = 0; i < sims.Count && st.SdtWho.Length < 120; i++) st.SdtWho += (i > 0 ? "; " : "") + sims[i].FullName + " (" + SwfIa(sims[i]) + ")";
                c[kSdtHeld]++;
                c[kSdtMetres] += (int)(d1 - d2 + 0.5f);
                SdtPush(sim, sims);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSdtErrors]++; return keep; }
        }

        static void SdtPush(Sim sim, List<Sim> sims)
        {
            List<Sim> list = null;
            foreach (Sim b in sims)
                if (RoutingComponent.IsSimPushable(sim, b)) { if (list == null) list = new List<Sim>(); list.Add(b); }
            if (list != null) sim.RoutingComponent.PushSims(list, false);  // the game's call in this handler: no wait for the pushed Sims
        }

        // Before the game's cycle body. True = a held wait handled this cycle (keep = the cycle's answer, the body is skipped).
        static bool SdtHeldCycle(object action, Sim sim, Route path, out bool keep)
        {
            keep = true;
            if (sim == null || path == null || sSwf.Count == 0) return false;
            SwfState st;
            if (!sSwf.TryGetValue(sim.ObjectId.Value, out st) || !object.ReferenceEquals(st.Action, action) || !st.SdtHeld) return false;
            int[] c = PatchCounters();
            try
            {
                List<Sim> sims = new List<Sim>();
                int others = 0, atEnd = 0;
                bool pushOrCancel = sim.HasExitReason(ExitReason.CancelExternal | ExitReason.MidRoutePushRequested);
                bool ignoring = sim.SimRoutingComponent.ShouldIgnoreAllObstacles;
                if (!pushOrCancel && !ignoring && path.PlanResult.Succeeded()) SdtObstacles(sim, path, sims, out others, out atEnd);
                else if (!path.PlanResult.Succeeded()) others = 1;  // nothing to follow: the game's body decides
                int d = SimDetourCore.Held(pushOrCancel, ignoring, sims.Count, others, SimClock.ElapsedTime(TimeUnit.Minutes, st.Start), HhGraceMin());
                switch (d)
                {
                    case SimDetourCore.kExitEa:
                        // the game's own exit, as in its body: a cancel without a push ends the route
                        if (!sim.HasExitReason(ExitReason.MidRoutePushRequested)) sSwfReturn.SetValue(action, RouteAction.ActionResult.Terminate);
                        ((RouteAction)action).AddFailureExplanation(RouteAction.FailureExplanation.CancelledByScript);
                        sSwfElected.SetValue(action, true);
                        c[kSdtExitEa]++; SdtEnd(st, sim, "push or cancel");
                        keep = false; return true;
                    case SimDetourCore.kClear:
                        sSwfReturn.SetValue(action, RouteAction.ActionResult.ContinueAndFollowPath);
                        sSwfElected.SetValue(action, true);
                        c[kSdtClear]++; SdtEnd(st, sim, "way clear");
                        keep = false; return true;
                    case SimDetourCore.kGrace:
                        sim.SimRoutingComponent.StartIgnoringObstacles(Instantiator.kSimPassMinutes);
                        sSwfReturn.SetValue(action, RouteAction.ActionResult.ContinueAndFollowPath);
                        sSwfElected.SetValue(action, true);
                        c[kSdtGrace]++; SdtEnd(st, sim, "walked through after the grace");
                        keep = false; return true;
                    case SimDetourCore.kDrop:
                        c[kSdtDrop]++; SdtEnd(st, sim, "object in the way, game's wait");
                        return false;  // the game's body runs this cycle
                    default:
                        c[kSdtSkippedCycles]++;
                        SdtPush(sim, sims);
                        return true;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSdtErrors]++; st.SdtHeld = false; return false; }
        }

        static void SdtEnd(SwfState st, Sim sim, string how)
        {
            st.SdtHeld = false;
            SdtLine(st, sim, "held, end " + how, st.SdtDirect, st.SdtDetour, st.SdtWho);
        }

        static void SdtLine(SwfState st, Sim sim, string what, float direct, float detour, string who)
        {
            if (!ShortcutOn("simdetourlog")) return;
            int[] c = PatchCounters();
            if (c[kSdtLines] >= 400) return;
            c[kSdtLines]++;
            Vector3 p = sim.Position;
            DiagLine("simdetour: " + sim.FullName + " " + (sim == PlumbBob.SelectedActor ? "selected" : sim.IsInActiveHousehold ? "household" : "npc") + ", "
                + SwfIa(sim) + ": " + what + ", route " + direct.ToString("0.0") + " m, detour " + detour.ToString("0.0") + " m, after "
                + SimClock.ElapsedTime(TimeUnit.Minutes, st.Start).ToString("0.0") + " sim-min, at " + p.x.ToString("0.0") + "," + p.y.ToString("0.0") + "," + p.z.ToString("0.0")
                + (string.IsNullOrEmpty(who) ? "" : ", in the way: " + who));
        }

        // SimDetourCheck run|result (docs/977 §3). result also writes one log line (queue logRequire reads ts3native.log).
        public static object SimDetourCheck(string what)
        {
            int[] c = PatchCounters();
            string line = "simdetour result (switch " + (ShortcutOn("simdetour") ? "on" : "off") + "): would " + kSdtWould + "=" + c[kSdtWould]
                + ", fixed " + kSdtHeld + "=" + c[kSdtHeld] + ", errors " + kSdtErrors + "=" + c[kSdtErrors] + ", exempt " + kSdtExempt + "=" + c[kSdtExempt]
                + ", long " + kSdtLong + "=" + c[kSdtLong] + ", checks " + kSdtChecks + "=" + c[kSdtChecks] + ", refused " + kSdtRefused + "=" + c[kSdtRefused]
                + "; hh " + (ShortcutOn("simdetourhh") ? "on" : "off");
            if (what == "result") { DiagLine(line); return line; }
            if (what != "run") return "simdetour <run|result>";
            return line;
        }
    }
}
