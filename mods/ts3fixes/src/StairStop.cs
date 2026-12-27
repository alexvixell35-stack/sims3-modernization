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

        // doorstop / doorstophh (docs/737, default off; doorstophh defaults on and acts only with doorstop): the door sibling.
        // [verified, decompiled RoutingComponent / PortalRouteThroughAction / PortalTraversalAction] A door, arch or gate is a
        // RouteThroughPortalObject: the route's PortalPath runs as PortalRouteThroughAction (the walk to the door's lane start,
        // OnApproachingPortalObject opens the door), then the PortalTraversalPath as PortalTraversalAction (through the
        // opening, AvoidanceEnabled = false: no obstacle event there). During the first walk the obstacle wait is on (EA turns
        // only the destination wait off, and only for a non-preferred lane), so Sims at the door insert
        // ObstacleEncounteredRouteInterruptAction: Kill (PortalRouteThroughAction.Kill makes it an emergency stop), DoPortal
        // answers Continue, CancelApproachingPortalObject (the door closes again), PortalAction.PerformAction frees the lane,
        // the wait runs with its cycle-0 replan disallowed (OnEnqueue: previous action is a PortalAction), and the walk starts
        // over: the stop at the door the stairs had. Same rule (StairStopCore.Decide), own switches and counters (8140-8149).
        const int kDstBase = 8140 /* 8140-8145: events, passed, would, exempt, kept: object, kept: not near (kStp* order) */,
            kDstStops = 8146, kDstStopsHh = 8147, kDstStopsAfterGo = 8148, kDstErrors = 8149;
        static string sDstLastError = "";

        static bool DstOn() { return ShortcutOn("doorstop"); }
        static bool DstHh() { return DstOn() && ShortcutOn("doorstophh"); }

        // The portal walk an obstacle event belongs to: 1 = the walk to a stair / spiral / ladder lane start (animation not
        // begun), 2 = the walk to a door / arch / gate lane start, 0 = neither.
        static int StpWalkKind(FollowRouteAction fa)
        {
            PortalAnimateThroughAction pa = fa as PortalAnimateThroughAction;
            if (pa != null)
            {
                string kind; bool straight;
                return !pa.AnimationStarted && pa.PortalObject != null && SflWatched(pa.PortalObject.PortalComponent, out kind, out straight) ? 1 : 0;
            }
            PortalRouteThroughAction rt = fa as PortalRouteThroughAction;
            return rt != null && rt.PortalObject is CommonDoor ? 2 : 0;
        }

        // SpsSteerHook.ObstHook (ShareLanes.cs), before simpass. True = the timer was started (the game's handler skips the Sims).
        static bool StpObst(Sim sim, FollowRouteAction fa, IList<ObjectGuid> obstacles)
        {
            int[] c = PatchCounters();
            bool door = false;
            try
            {
                int walk = StpWalkKind(fa);
                if (walk == 0) return false;
                door = walk == 2;
                bool on = door ? DstOn() : StpOn();
                bool hh = door ? DstHh() : StpHh(), scopeAll = hh || !on;  // off: count what both switches would do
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
                int d = StairStopCore.Decide(on, all, true, near, sims, others);
                if (d == StairStopCore.kNone) return false;
                int b0 = door ? kDstBase : kStpEvents;  // same slot order for both
                c[b0]++;
                if (!door) StpNote(sim, sims, others, d);
                else sDstLastGo = d == StairStopCore.kGo ? sim : null;
                switch (d)
                {
                    case StairStopCore.kKeptObject: c[b0 + (kStpKeptObject - kStpEvents)]++; return false;
                    case StairStopCore.kKeptFar: c[b0 + (kStpKeptFar - kStpEvents)]++; return false;
                    case StairStopCore.kWould: c[b0 + (kStpWould - kStpEvents)]++; return false;
                    case StairStopCore.kExempt: c[b0 + (kStpExempt - kStpEvents)]++; return false;
                }
                sim.SimRoutingComponent.StartIgnoringObstacles(Math.Max(0.5f, Instantiator.kSimPassMinutes));  // the game's own timer
                c[b0 + (kStpGo - kStpEvents)]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { if (door) DstError(e); else StpError(e); return false; }
        }

        static Sim sDstLastGo;  // the walker doorstop passed at this event (StpDoorAfter reads it right after the game's handler)

        // SpsSteerHook.ObstHook, after the game's handler: inserted = it answered true, which on a walk to a door lane start
        // means it queued the obstacle wait (the door stop). Seen either way.
        static void StpDoorAfter(Sim sim, FollowRouteAction fa, bool inserted)
        {
            Sim passed = sDstLastGo;
            sDstLastGo = null;
            if (!inserted || sim == null) return;
            try
            {
                if (StpWalkKind(fa) != 2) return;
                int[] c = PatchCounters();
                c[kDstStops]++;
                if (IsPlayerSim(sim)) c[kDstStopsHh]++;
                if (passed == sim) c[kDstStopsAfterGo]++;  // must stay 0 with doorstop on
            }
            catch (ResetException) { throw; }
            catch (Exception e) { DstError(e); }
        }

        static void DstError(Exception e)
        {
            int[] c = PatchCounters();
            if (c[kDstErrors]++ < 3) { sDstLastError = e.GetType().Name + ": " + e.Message; DiagLine("doorstop: error " + sDstLastError); }
        }

        static string DstCounters()
        {
            int[] c = PatchCounters();
            int b0 = kDstBase;
            return "doorstop (" + (DstOn() ? "on" : "off") + ", hh " + (DstHh() ? "on" : "off") + "): door approach obstacle events " + c[b0]
                + ", passed " + c[b0 + 1] + ", would pass (off) " + c[b0 + 2] + ", exempt " + c[b0 + 3] + ", kept: object " + c[b0 + 4]
                + ", kept: not near " + c[b0 + 5] + "; door stops (obstacle wait on the walk to the door) " + c[kDstStops] + " (household " + c[kDstStopsHh]
                + "); stops after a pass " + c[kDstStopsAfterGo] + ", errors " + c[kDstErrors] + (sDstLastError.Length > 0 ? " (last " + sDstLastError + ")" : "");
        }

        // DoorStopCheck result | run (rules with controls; the walk-kind rule on null).
        public static object DoorStopCheck(string what)
        {
            try
            {
                if (what == "run")
                {
                    bool ok = StairStopCore.Decide(true, true, true, true, 2, 0) == StairStopCore.kGo
                        && StairStopCore.Decide(true, true, true, true, 1, 1) == StairStopCore.kKeptObject
                        && StairStopCore.Decide(false, true, true, true, 1, 0) == StairStopCore.kWould
                        && StpWalkKind(null) == 0;
                    return "DoorStopCheck run: rules " + (ok ? "ok" : "WRONG") + "; " + DstCounters();
                }
                return DstCounters();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { return "DoorStopCheck: " + e.GetType().Name + ": " + e.Message; }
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
