using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Chained flights: the top of one straight flight next to the bottom of the next (L0 -> L1 -> L2, or a basement flight
    // whose top lies by the ground flight's bottom), docs/877. The hooks are StairFlow.cs's (SflBefore / SflStep /
    // SflExitHook); this file holds the decisions and the check.
    //   [verified, decompiled] Between two flights the route has no plain walk: path 0 is the approach to flight 1 (a
    //   PortalPath, walked by PortalAnimateThroughAction.DoPortal, then OnPortalStart climbs), path 1 is already the
    //   approach to flight 2 (PortalPath, object = flight 2). Flight 2's DoPortal computes its walk's start flags with
    //   GetDefaultRouteStartFlags, which reads the PREVIOUS action's UseStartAnimWhenExitingPortal (flight 1's).
    //   Bug (ours, stairflow): StairFlow's DoPortal hook (SflBefore) replaces the Sim's use record before the game body runs,
    //     so SflExitHook compared flight 1's action with flight 2's record and kept the start animation. stairflow's exit
    //     decision never applied when a stair, ladder or spiral approach followed a flight. Fixed (under stairchain): the
    //     decision is carried in its own record until the game reads it.
    //   Relaxation: stairflow keeps EA's stop-and-face when the heading is more than kStairFlowDeg off the lane. Between
    //     chained flights (flight 2's approach is at most kStairChainLen long) stairchain drops flight 1's start animation
    //     and flight 2's stop animation at any angle: the Sim walks off one flight into the next; the stair walk itself
    //     turns it onto the lane (a quick turn at the first step, a visual glitch at stairs, allowed by the player).
    //   Not changed: lanes, lane locks, the route, the walk; nobody is moved; no player order is redirected.
    // Scope: stairchain (NPCs, default off); stairchainhh (household and selected Sims, default on, acts only with stairchain).
    // Counters 7800-7807 (kCounterSlots 7840). Check: StairChainCheck.
    public static partial class Fixes
    {
        const int kSchExit = 7800, kSchExitWould = 7801, kSchStop = 7802, kSchStopWould = 7803, kSchExempt = 7804,
            kSchCarried = 7805, kSchCarryWould = 7806, kSchErrors = 7807;
        const float kSchMaxGapMin = 0.5f;  // sim-minutes between flight 1's end and flight 2's approach (no walk, wait or replan between)

        // The route's path 1 (the walk after the flight being climbed) is the approach to another straight flight nearby.
        static bool SchNextIsFlight(Route r, ulong flightId)
        {
            try
            {
                if (r == null || r.GetNumPaths() < 2) return false;
                PathData pd = r.GetPathData(1u);
                bool portal = pd.PathType == PathType.PortalPath;
                GameObject next = portal ? GameObject.GetObject(pd.ObjectId) : null;
                bool straight = next != null && next.PortalComponent != null && next.PortalComponent.GetType() == typeof(Stairs.StairsPortalComponent);
                return StairChainCore.IsChainNext(portal, straight, next != null && next.ObjectId.Value == flightId,
                    portal ? r.GetPathLength(1u) : -1f, Instantiator.kStairChainLen);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSchErrors]++; return false; }
        }

        // true = drop the animation (stairchain on and in scope); counts go / would / exempt.
        static bool SchDecide(Sim sim, int[] c, int goSlot, int wouldSlot)
        {
            int d = StairChainCore.Decide(ShortcutOn("stairchain"), ShlScope(sim, ShortcutOn("stairchainhh")), true);
            if (d == StairChainCore.kGo) { c[goSlot]++; return true; }
            if (d == StairChainCore.kWould) c[wouldSlot]++;
            else if (d == StairChainCore.kExempt) c[kSchExempt]++;
            return false;
        }

        // #957 review: records whose Sim is gone (reset, destroyed) are dropped; the table is also cleared at world quit.
        static void SchPrune()
        {
            if (sSchExitOf.Count == 0) return;
            List<ulong> dead = null;
            foreach (ulong id in sSchExitOf.Keys)
            {
                Sim s = Sims3.Gameplay.Abstracts.GameObject.GetObject<Sim>(new ObjectGuid(id));
                if (!StairChainCore.KeepRecord(s != null && !s.HasBeenDestroyed)) { if (dead == null) dead = new List<ulong>(); dead.Add(id); }
            }
            if (dead != null) foreach (ulong id in dead) sSchExitOf.Remove(id);
        }

        public static void StairChainWorldQuit() { FixGateCore.Forget(sSchExitOf); }

        // The previous flight's exit decision (stairflow or stairchain) survives the next portal's SflBefore.
        static void SchCarryExit(Sim sim, SflUse prev)
        {
            int[] c = PatchCounters();
            int d = StairChainCore.Decide(ShortcutOn("stairchain"), ShlScope(sim, ShortcutOn("stairchainhh")), true);
            if (d == StairChainCore.kGo) { SchPrune(); sSchExitOf[sim.ObjectId.Value] = prev.Action; }
            else if (d == StairChainCore.kWould) c[kSchCarryWould]++;
            else c[kSchExempt]++;
            if (d != StairChainCore.kGo) prev.StartDropped = false;  // never read: the start animation plays
            prev.NoStart = false;
        }

        static string SchCounters()
        {
            int[] c = PatchCounters();
            return "stairchain: exits without the start anim " + c[kSchExit] + " (would " + c[kSchExitWould] + "), chained approaches without the stop anim "
                + c[kSchStop] + " (would " + c[kSchStopWould] + "), carried exit decisions applied " + c[kSchCarried] + " (would " + c[kSchCarryWould]
                + "), exempt " + c[kSchExempt] + ", errors " + c[kSchErrors] + ", records " + sSchExitOf.Count;
        }

        // StairChainCheck result | run
        public static object StairChainCheck(string what)
        {
            try
            {
                if (what == "run")
                {
                    bool ok = StairChainCore.IsChainNext(true, true, false, 2f, 3f)
                        && !StairChainCore.IsChainNext(true, true, true, 2f, 3f)
                        && !StairChainCore.IsChainNext(true, true, false, 5f, 3f)
                        && !StairChainCore.IsChainNext(false, false, false, 1f, 3f)
                        && StairChainCore.IsChainedApproach(true, true, 0f, 0.5f)
                        && !StairChainCore.IsChainedApproach(true, true, 2f, 0.5f)
                        && StairChainCore.Decide(true, true, true) == StairChainCore.kGo
                        && StairChainCore.Decide(false, true, true) == StairChainCore.kWould
                        && StairChainCore.Decide(true, false, true) == StairChainCore.kExempt
                        && StairChainCore.Decide(true, true, false) == StairChainCore.kNo;
                    return "StairChainCheck run: rules " + (ok ? "ok" : "WRONG") + ", stairchain " + (ShortcutOn("stairchain") ? "on" : "off")
                        + ", stairchainhh " + (ShortcutOn("stairchainhh") ? "on" : "off") + ", stairflow " + (ShortcutOn("stairflow") ? "on" : "off")
                        + ", stairflowhh " + (ShortcutOn("stairflowhh") ? "on" : "off") + ", kStairChainLen " + Instantiator.kStairChainLen.ToString("0.0")
                        + " m; " + SchCounters();
                }
                return SchCounters() + "; " + SflCounters();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { return "StairChainCheck: " + e.GetType().Name + ": " + e.Message; }
        }
    }
}
