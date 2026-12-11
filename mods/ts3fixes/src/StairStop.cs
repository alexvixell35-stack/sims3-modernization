using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Routing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // stairstop / stairstophh (docs/697, default off; stairstophh defaults on and acts only with stairstop). Bug: a Sim that
    // walks to the start of a stair, spiral stair or ladder lane stops, frees the lane and starts over when another Sim
    // stands at or near the lane start.
    //
    // [verified, decompiled Sims3.Gameplay.Routing] PortalAnimateThroughAction.DoPortal walks the Sim to the lane start with
    // FollowRouteAction.PerformRoute; it turns the obstructed-destination wait off for that walk (DestinationObstructedEnabled
    // = false: EA's intent is that a Sim on the lane start does not stop the walker), but SimSteeringAdaptor
    // .HandleEventEncounteredObstacles still inserts an ObstacleEncounteredRouteInterruptAction for the same Sims, until
    // AnimationStarted is set (it returns early only after that). The interrupt kills the walk (KillType.Kill), PerformRoute
    // answers Continue, DoPortal skips OnPortalStart, PortalAction.PerformAction frees the lane, and the interrupt's
    // stand-and-wait runs with its cycle-0 replan disallowed (OnEnqueue: previous action is a PortalAction). When it ends, the
    // portal action runs again, and with the Sim still in place the next walk is killed at once (logs: approach 0.03 s,
    // repeated up to 13 times, 44 s, docs/697 §2). Interaction cancels and pushes end the walk with KillType.Cancel
    // (Terminate), not Continue, so they are not this.
    //
    // Fix (StairStopCore.Decide): at that obstacle event on the walk to a watched lane start, with only Sims (toddler or
    // older) in the way and the walker or one of them within kClipPortalNear of a portal lane, the game's own
    // ignore-obstacles timer is started (kSimPassMinutes, the simpass tunable), so the game's handler skips them and the walk
    // goes on into the stair animation (clipping at portals is allowed). An object in the way keeps EA's wait. simpass
    // covers the same event for any portal but keeps the wait when a blocker stands at the route's final end, and its
    // household switch is a separate decision; stairstop is the stair-only rule.
    //
    // Seen (either way): every DoPortal answer Continue at a watched portal is counted by what the game put after the portal
    // action (obstacle wait / change destination / replan / other / none), and stairtimelog's line names it.
    // Counters 7880-7899 (kCounterSlots 7900). Check: StairStopCheck.
    public static partial class Fixes
    {
        const int kStpEvents = 7880, kStpGo = 7881, kStpWould = 7882, kStpExempt = 7883, kStpKeptObject = 7884, kStpKeptFar = 7885,
            kStpStops = 7886, kStpKillBase = 7887 /* 7887-7891: StairStopCore.kKill* */, kStpErrors = 7892, kStpStopsHh = 7893,
            kStpStopsAfterGo = 7894;

        class StpLast { public int Sims, Others, Decision; public float T; }
        static readonly Dictionary<ulong, StpLast> sStpLast = new Dictionary<ulong, StpLast>();
        static readonly List<Sim> sStpSeen = new List<Sim>(4);
        const int kStpMaxTable = 256;
        static string sStpLastError = "";

        static bool StpOn() { return ShortcutOn("stairstop"); }
        static bool StpHh() { return StpOn() && ShortcutOn("stairstophh"); }

        // SpsSteerHook.ObstHook (ShareLanes.cs), before simpass. True = the timer was started (the game's handler skips the Sims).
        static bool StpObst(Sim sim, FollowRouteAction fa, IList<ObjectGuid> obstacles)
        {
            int[] c = PatchCounters();
            try
            {
                PortalAnimateThroughAction pa = fa as PortalAnimateThroughAction;
                if (pa == null || pa.AnimationStarted || pa.PortalObject == null) return false;
                string kind; bool straight;
                if (!SflWatched(pa.PortalObject.PortalComponent, out kind, out straight)) return false;
                bool hh = StpHh(), scopeAll = hh || !StpOn();  // off: count what both switches would do
                int sims = 0, others = 0;
                bool all = ShlScope(sim, scopeAll);
                sStpSeen.Clear();
                for (int i = 0; i < obstacles.Count; i++)
                {
                    GameObject o = GameObject.GetObject(obstacles[i]);
                    if (o == null || o == sim) continue;
                    Sim b = o as Sim;
                    if (b == null || b.HasBeenDestroyed || b.SimDescription == null || !b.SimDescription.ToddlerOrAbove) { others++; continue; }
                    if (b.RoutingComponent != null && b.RoutingComponent.RoutingParent == sim) continue;  // the game skips its own followers too
                    sims++;
                    sStpSeen.Add(b);
                    if (!ShlScope(b, scopeAll)) all = false;
                }
                bool near = sims > 0 && others == 0 && ShlNearPortal(sim, sStpSeen);
                sStpSeen.Clear();
                int d = StairStopCore.Decide(StpOn(), all, true, near, sims, others);
                if (d == StairStopCore.kNone) return false;
                c[kStpEvents]++;
                StpNote(sim, sims, others, d);
                switch (d)
                {
                    case StairStopCore.kKeptObject: c[kStpKeptObject]++; return false;
                    case StairStopCore.kKeptFar: c[kStpKeptFar]++; return false;
                    case StairStopCore.kWould: c[kStpWould]++; return false;
                    case StairStopCore.kExempt: c[kStpExempt]++; return false;
                }
                sim.SimRoutingComponent.StartIgnoringObstacles(Math.Max(0.5f, Instantiator.kSimPassMinutes));  // the game's own timer
                c[kStpGo]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { StpError(e); return false; }
        }

        static void StpNote(Sim sim, int sims, int others, int d)
        {
            ulong id = sim.ObjectId.Value;
            StpLast l;
            if (!sStpLast.TryGetValue(id, out l))
            {
                if (sStpLast.Count >= kStpMaxTable) sStpLast.Clear();
                l = new StpLast();
                sStpLast[id] = l;
            }
            l.Sims = sims; l.Others = others; l.Decision = d; l.T = SflNow();
        }

        // PortalAdaptorHook.DoPortalHook (PortalAdaptorLeak.cs), when DoPortal answered Continue: what stopped the walk.
        // Returns the text for the stairtime line, null when the portal is not watched.
        static string StpKilled(FollowRouteAction action, Sim sim, GameObject portal)
        {
            try
            {
                string kind; bool straight;
                if (sim == null || portal == null || sim.RoutingComponent == null || !SflWatched(portal.PortalComponent, out kind, out straight)) return null;
                int[] c = PatchCounters();
                c[kStpStops]++;
                if (IsPlayerSim(sim)) c[kStpStopsHh]++;
                RouteAction next = sim.RoutingComponent.GetRouteActionAfter(action);
                int k = StairStopCore.Killer(next == null ? null : next.GetType().Name);
                c[kStpKillBase + k]++;
                string s = "stopped by " + (k == StairStopCore.kKillOther ? "interrupt " + next.GetType().Name : StairStopCore.KillerName(k));
                StpLast l;
                if (k == StairStopCore.kKillObstacle && sStpLast.TryGetValue(sim.ObjectId.Value, out l) && SflNow() - l.T < 1f)
                {
                    s += " (" + l.Sims + " Sims, " + l.Others + " objects; stairstop " + StpDecisionName(l.Decision) + ")";
                    if (l.Decision == StairStopCore.kGo) c[kStpStopsAfterGo]++;  // must stay 0 with stairstop on
                }
                return s;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { StpError(e); return null; }
        }

        static string StpDecisionName(int d)
        {
            switch (d)
            {
                case StairStopCore.kGo: return "passed";
                case StairStopCore.kWould: return "would pass (off)";
                case StairStopCore.kExempt: return "exempt (household)";
                case StairStopCore.kKeptObject: return "kept: object";
                case StairStopCore.kKeptFar: return "kept: not near the lane";
                default: return "none";
            }
        }

        static void StpError(Exception e)
        {
            int[] c = PatchCounters();
            if (c[kStpErrors]++ < 3) { sStpLastError = e.GetType().Name + ": " + e.Message; DiagLine("stairstop: error " + sStpLastError); }
        }

        static string StpCounters()
        {
            int[] c = PatchCounters();
            string kills = "";
            for (int k = 0; k < StairStopCore.kKills; k++) kills += (k > 0 ? ", " : "") + StairStopCore.KillerName(k) + " " + c[kStpKillBase + k];
            return "stairstop (" + (StpOn() ? "on" : "off") + ", hh " + (StpHh() ? "on" : "off") + "): stair approach obstacle events " + c[kStpEvents]
                + ", passed " + c[kStpGo] + ", would pass (off) " + c[kStpWould] + ", exempt " + c[kStpExempt] + ", kept: object " + c[kStpKeptObject]
                + ", kept: not near " + c[kStpKeptFar] + "; stair stops (DoPortal Continue) " + c[kStpStops] + " (household " + c[kStpStopsHh] + ") by " + kills
                + "; stops after a pass " + c[kStpStopsAfterGo] + ", errors " + c[kStpErrors] + (sStpLastError.Length > 0 ? " (last " + sStpLastError + ")" : "");
        }

        // StairStopCheck result | run (rules with controls).
        public static object StairStopCheck(string what)
        {
            try
            {
                if (what == "run")
                {
                    bool ok = StairStopCore.Decide(true, true, true, true, 1, 0) == StairStopCore.kGo
                        && StairStopCore.Decide(true, true, true, true, 1, 1) == StairStopCore.kKeptObject
                        && StairStopCore.Decide(true, true, true, false, 1, 0) == StairStopCore.kKeptFar
                        && StairStopCore.Decide(false, true, true, true, 1, 0) == StairStopCore.kWould
                        && StairStopCore.Decide(true, false, true, true, 1, 0) == StairStopCore.kExempt
                        && StairStopCore.Decide(true, true, false, true, 1, 0) == StairStopCore.kNone
                        && StairStopCore.Killer("ObstacleEncounteredRouteInterruptAction") == StairStopCore.kKillObstacle;
                    return "StairStopCheck run: rules " + (ok ? "ok" : "WRONG") + "; " + StpCounters();
                }
                return StpCounters();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { return "StairStopCheck: " + e.GetType().Name + ": " + e.Message; }
        }
    }
}
