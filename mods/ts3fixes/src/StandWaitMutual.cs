using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // standwaitmutual (docs/12239, default on). Two Sims hold each other up although the plan of the one who waits succeeds.
    //
    // [verified, decompiled ObstacleEncounteredRouteInterruptAction] The obstacle wait replans each cycle. When the plan
    // succeeds and a Sim is still on it, the game pushes that Sim, unless it is walking itself: CollectObstacles counts a
    // Sim with a route of its own as pushable only while it is in one of the two obstacle waits. A Sim that waits for a
    // lane (the lift in use, a door held by somebody) has a route and stands, so nobody asks it to move. When the lane it
    // waits for is held by the walker, neither can go on, and after the wait's 20 sim-minutes the walker's route fails.
    // standwaitfix acts on failed plans only, so it never sees this wait.
    //
    // Fix, at the end of a cycle that the game, standwaitfix, simpass and clipwait all want to go on: at least one Sim on
    // the way stands in a walk of its own, and only Sims and pets are on the way -> the game's own ignore-obstacles timer
    // and its own "continue and follow the path", at once near a portal, elsewhere after the shared grace. No teleport, no
    // new goal, no lane or line touched. Kept as the game has it: a Sim at the route's end, the walker's partner on the
    // way, toddlers walking.
    // Off = compare mode: the would counter, once per wait. Counters 114890-114893. Check: StandwaitmutualCheck.
    public static partial class Fixes
    {
        const int kSwmWould = 114890, kSwmFixed = 114891, kSwmErrors = 114892, kSwmKept = 114893;
        const int kSwmLogLines = 40;  // per session
        static int sSwmLines;
        static readonly Type sSwmLaneWait = typeof(PortalComponent).GetNestedType("AcquireLaneRouteAction", BindingFlags.NonPublic);

        // A Sim on a walk of its own that stands: in an obstacle wait it has not left, waiting for a lane, or not moved since the last cycle.
        static bool SwmHeld(Sim b, SwfState st)
        {
            if (b.SimRoutingComponent == null || !b.IsRouting) return false;
            Vector3 at = b.Position, was;
            if (st.SwmAt == null) st.SwmAt = new Dictionary<ulong, Vector3>();
            bool stood = st.SwmAt.TryGetValue(b.ObjectId.Value, out was) && StandWaitMutualCore.Stood(at.x - was.x, at.y - was.y, at.z - was.z);
            st.SwmAt[b.ObjectId.Value] = at;
            RouteAction ra = b.SimRoutingComponent.GetCurrentRouteAction();
            if (ra == null) return stood;
            Type t = ra.GetType();
            if (t == sSwfType) return !(bool)sSwfElected.GetValue(ra);
            return stood || t == sClwDobType || t == sSwmLaneWait;
        }

        // From ClwObstacleCycle (ClipWait.cs), when nobody ended the wait. true = keep waiting.
        static bool SwmCycle(object action, Sim sim, Route path, SwfState st)
        {
            int[] c = PatchCounters();
            try
            {
                if (sim.SimRoutingComponent == null || !path.PlanResult.Succeeded()) return true;
                float elapsed = SimClock.ElapsedTime(TimeUnit.Minutes, st.Start);
                ClwSeen s = ClwGather(sim, path, elapsed, ObjectGuid.InvalidObjectGuid, true, true);
                StandWaitMutualCore.Case k = new StandWaitMutualCore.Case();
                k.PlanOk = true;
                k.OnWay = s.Case.SimsOnWay;
                for (int i = 0; i < s.Sims.Count; i++)
                {
                    if (SwmHeld(s.Sims[i], st)) k.Held++;
                    if (SwfPartner(sim, s.Sims[i])) k.Partner = true;
                }
                k.Toddler = sim.SimDescription == null || sim.SimDescription.Toddler;
                k.Others = s.Case.Others > 0;
                k.AtEnd = s.Case.SimAtDest;
                k.ElapsedMin = elapsed; k.GraceMin = s.Case.GraceMin;
                if (k.Held == 0) return true;
                k.NearPortal = ShlNearPortal(sim, s.Sims);
                int d = StandWaitMutualCore.Decide(ShortcutOn("standwaitmutual"), k);
                if (d == StandWaitMutualCore.kNone) return true;
                if (d != StandWaitMutualCore.kGo)
                {
                    if (!st.SwmCounted) { st.SwmCounted = true; c[d == StandWaitMutualCore.kWould ? kSwmWould : kSwmKept]++; SwmLog(d == StandWaitMutualCore.kWould ? "would walk on" : "kept", sim, s, k); }
                    return true;
                }
                sim.SimRoutingComponent.StartIgnoringObstacles(Math.Max(0.5f, Instantiator.kClipWaitMinutes));  // the game's own timer
                sSwfReturn.SetValue(action, RouteAction.ActionResult.ContinueAndFollowPath);
                sSwfElected.SetValue(action, true);
                c[kSwmFixed]++;
                SwmLog("walks on", sim, s, k);
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception e)
            {
                c[kSwmErrors]++;
                if (sSwmLines++ < kSwmLogLines) DiagLine("standwaitmutual: error: " + e.GetType().Name + ": " + e.Message);
                return true;
            }
        }

        static void SwmLog(string what, Sim sim, ClwSeen s, StandWaitMutualCore.Case k)
        {
            if (sSwmLines++ >= kSwmLogLines) return;
            DiagLine("standwaitmutual: " + sim.FullName + " (" + SwfIa(sim) + ") " + what + " after " + k.ElapsedMin.ToString("0.0") + " sim-min, " + (k.NearPortal ? "near a portal" : "past the grace")
                + ", in the way " + s.Names + ", standing in a walk " + k.Held + " of " + k.OnWay + (k.Others ? ", an object too" : "") + (k.AtEnd ? ", at the route's end" : "") + (k.Partner ? ", his partner" : "") + ", at " + V(sim.Position));
        }

        // StandwaitmutualCheck run: the rule with controls; result: the counters, also to ts3native.log for the queue's logRequire. Read-only.
        public static object StandwaitmutualCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("standwaitmutual");
            if (what == "result")
            {
                string line = "standwaitmutual result (switch " + (on ? "on" : "off") + "): would " + kSwmWould + "=" + c[kSwmWould] + ", fixed " + kSwmFixed + "=" + c[kSwmFixed]
                    + ", errors " + kSwmErrors + "=" + c[kSwmErrors] + ", kept " + c[kSwmKept];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "standwaitmutual <run|result>";
            StandWaitMutualCore.Case k = new StandWaitMutualCore.Case();
            k.PlanOk = true; k.OnWay = 1; k.Held = 1; k.NearPortal = true; k.GraceMin = 2.5f;
            bool fixedNow = StandWaitMutualCore.Decide(on, k) == StandWaitMutualCore.kGo;
            k.AtEnd = true;
            bool controls = StandWaitMutualCore.Decide(true, k) == StandWaitMutualCore.kKept;
            k.AtEnd = false; k.Held = 0;
            controls &= StandWaitMutualCore.Decide(true, k) == StandWaitMutualCore.kNone;
            return "standwaitmutual check (switch " + (on ? "on" : "off") + "): controls ok=" + controls + ", " + GlMembers((sSwfMissing + (sSwmLaneWait == null ? " AcquireLaneRouteAction" : "")).Trim())
                + "; verdict: " + GlVerdict(on, fixedNow, controls, sSwfMissing.Length == 0 && sSwmLaneWait != null);
        }
    }
}
