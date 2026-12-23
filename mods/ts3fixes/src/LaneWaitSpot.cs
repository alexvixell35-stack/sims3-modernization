using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Routing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // lanewaitspot / lanewaitspothh (docs/686 §49, lanewaitspot ON since the 2026-12-03 import, lanewaitspothh off). EA bug: a lane wait fails the whole route when no waiting
    // spot can be found.
    //   [verified, decompiled] PortalAction.PerformAction: with every lane of a portal refused (another Sim holds the
    //   one-direction lane from the other end), the route is interrupted with
    //   PortalComponent.WaitForLaneAndPlantToItRouteInterruptCallback. For every portal but elevator doors that queues
    //   (1) a BasicFollowRouteAction on a plan PlanToPointRadialRange(Sim's position, 0.75-3 m, 45-degree cone away from
    //   the portal, the Sim's own lot and room), then (2) AcquireLaneRouteAction, which asks for the lane every quarter
    //   sim-minute for up to 20 sim-minutes. The callback never checks the plan. In a room with no free floor 0.75-3 m away
    //   in that cone (a small dead-end landing, a basement corner by the stairs) the plan fails with
    //   FailedBecauseNoDestinationSpecified (candidates 0), the walk returns Terminate, RoutingComponent's action loop
    //   clears every action, and the route fails: the Sim's order (a player's Go Here too) is dropped while the lane is
    //   only busy, and the wait in (2) that would have given the lane is never reached. Elevator doors skip (1) and queue
    //   (2) alone, so the game already has a "wait where you stand" path.
    //   [measured] stair_trial s713/s715 (docs/871): every one of 14 + 7 dropped Go Heres had exactly this plan.
    // Fix: after the game's own callback, when the waiting-spot walk it queued has a failed plan, that walk is taken out,
    // so the Sim waits for the lane where it stands (the elevator path). Nothing is redirected and nobody is moved; the
    // order goes on when the lane is given, or fails after the game's own 20 sim-minutes.
    // Works with: sharelanes / sharelaneshh (ShareLanes.cs) share the lane, so the callback is never reached for a Sim
    // they cover; this fix only acts where they did not (a switch off, an exempt Sim, a lane held by an exempt Sim, an
    // other portal kind). The hook is ShareLanes.cs's WaitHook (one patch on the callback), and the lane wait timing
    // (lanewaitlog, 4370-4374) counts these waits as well. clipwait / simpass / HandleIntersectionsAtDestination let the
    // Sim coming off the portal pass a Sim that waits at the lane end.
    // Scope: Sims the player does not control; household and selected Sims need lanewaitspothh.
    // Off = compare mode (counts what it would do). Counters 5110-5116.
    public static partial class Fixes
    {
        const int kLwsFailedWalks = 5110, kLwsStayed = 5111, kLwsWould = 5112, kLwsExempt = 5113,
            kLwsGotLane = 5114, kLwsGaveUp = 5115, kLwsErrors = 5116;

        static FieldInfo sLwsActions;   // RoutingComponent.mRouteActions (protected List<RouteAction>)
        static bool sLwsLooked;
        static readonly Dictionary<ulong, bool> sLwsStaying = new Dictionary<ulong, bool>();  // Sims waiting where they stand
        static string sLwsLast = "";

        // Called by ShareLanes.cs WaitHook right after the game's callback queued its walk and wait.
        static void LwsAfterWait(Sim s)
        {
            int[] c = PatchCounters();
            try
            {
                if (s == null || s.RoutingComponent == null) return;
                if (!sLwsLooked) { sLwsLooked = true; sLwsActions = typeof(RoutingComponent).GetField("mRouteActions", kInstAll); }
                RouteAction cur = s.RoutingComponent.GetCurrentRouteAction();
                BasicFollowRouteAction walk = cur == null ? null : s.RoutingComponent.GetRouteActionAfter(cur) as BasicFollowRouteAction;
                if (walk == null) return;   // elevator doors: the game queued the wait alone
                Route r = walk.RouteToBeFollowed;
                bool failed = r != null && !r.PlanResult.Succeeded();
                int d = LaneWaitSpotCore.Decide(failed, ShortcutOn("lanewaitspot"), ShlScope(s, ShortcutOn("lanewaitspothh")));
                if (d == LaneWaitSpotCore.kKeep) return;
                c[kLwsFailedWalks]++;
                sLwsLast = "lanewaitspot: " + s.FullName + " " + ShlWho(s) + ", " + SwfIa(s) + ": waiting-spot plan " + r.PlanResult.mType + " at " + V(s.Position)
                    + (d == LaneWaitSpotCore.kStay ? ", waits where it stands" : d == LaneWaitSpotCore.kWould ? ", would wait where it stands (off)" : ", exempt (household)");
                if (ShortcutOn("lanewaitlog")) DiagLine(sLwsLast);
                if (d == LaneWaitSpotCore.kWould) { c[kLwsWould]++; return; }
                if (d == LaneWaitSpotCore.kExempt) { c[kLwsExempt]++; return; }
                List<RouteAction> list = sLwsActions == null ? null : sLwsActions.GetValue(s.RoutingComponent) as List<RouteAction>;
                if (list == null || !list.Remove(walk)) { c[kLwsErrors]++; return; }
                c[kLwsStayed]++;
                if (sLwsStaying.Count > 64) sLwsStaying.Clear();  // entries leave when the wait ends; this bounds what killed routes left
                sLwsStaying[s.ObjectId.Value] = true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { c[kLwsErrors]++; if (c[kLwsErrors] <= 3) DiagLine("lanewaitspot: error: " + e.GetType().Name + ": " + e.Message); }
        }

        // Called by ShareLanes.cs ShlAcquireHook when the lane wait ends.
        static void LwsWaitEnd(Sim s, bool got)
        {
            if (s == null || sLwsStaying.Count == 0 || !sLwsStaying.Remove(s.ObjectId.Value)) return;
            PatchCounters()[got ? kLwsGotLane : kLwsGaveUp]++;
        }

        static string LwsCheck()
        {
            int[] c = PatchCounters();
            return "lanewaitspot " + (ShortcutOn("lanewaitspot") ? "on" : "off") + (ShortcutOn("lanewaitspothh") ? " (+hh)" : "")
                + ": failed waiting-spot walks " + c[kLwsFailedWalks] + ", waited in place " + c[kLwsStayed] + " (got the lane " + c[kLwsGotLane]
                + ", gave up " + c[kLwsGaveUp] + "), would " + c[kLwsWould] + ", exempt " + c[kLwsExempt] + ", errors " + c[kLwsErrors]
                + (sLwsLast.Length > 0 ? "; last: " + sLwsLast : "");
        }
    }
}
