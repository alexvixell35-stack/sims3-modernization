using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Routing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // The last steps to a ladder are not walked twice (docs/992).
    // [verified, decompiled Sims3.Gameplay.Objects.Ladder, Sims3.Gameplay.Routing] Ladder.LadderPortalComponent's
    // GetStartSlotsForApproachingSim always answers "not the planned lane", so PortalAnimateThroughAction.DoPortal always
    // (1) plans its own walk to the lane start, (2) walks it, (3) climbs and (4) returns ContinueAndPopPathAndReplan: the
    // rest of the route is planned again after every climb. PortalAction.ForceReplan (a footprint or part on the route
    // changed, an ExitReason.Replan) arriving during (2) sets mbReplan and adds InterruptionRequested: the walk stops, the
    // whole route is replanned (to the same ladder: the lane stays locked for the Sim), and the Sim walks to the foot
    // again. Once the climb has begun the game itself keeps such a request for after the portal.
    // [verified, logs] 37 of 147 ladder uses ended that way (1.19 s walked on average, then the stop and a new approach);
    // straight stairs 12 of 550.
    //   ladderkeep (ladderkeephh for household and selected Sims): a ForceReplan(load: false) for a ladder's portal action
    //     that is inside its walk to the lane start, within kClipPortalNear of that start and not older than
    //     kLadderKeepMinutes, is dropped: the walk goes on and the game's replan after the climb covers the request.
    //     Nobody is moved, no lane rule changes; what appeared in those last steps is walked through (portal clipping).
    //   spiralkeep (spiralkeephh): the same for spiral stairs (StaircaseSpiralPortalComponent answers "not the planned
    //     lane" every time too).
    // Off = compare mode (counted "would"). Counters 7240-7248 (kCounterSlots 7280). Check: LadderKeepCheck.
    public static partial class Fixes
    {
        const int kLkpKept = 7240, kLkpWould = 7241, kLkpExempt = 7242, kLkpFar = 7243, kLkpSpiKept = 7244, kLkpSpiWould = 7245, kLkpOld = 7246, kLkpErrors = 7247, kLkpSplit = 7248;

        static string sLkpMissing = "", sLkpLast = "";

        static void ApplyLadderKeep()
        {
            if (!Patch(typeof(PortalAnimateThroughAction), "ForceReplan", new Type[] { typeof(bool) }, typeof(LkpHook), "ForceHook", "ForceOrig"))
                sLkpMissing = "PortalAnimateThroughAction.ForceReplan";
        }

        static int LkpKind(GameObject portal)
        {
            PortalComponent pc = portal == null ? null : portal.PortalComponent;
            if (pc == null) return LadderKeepCore.kNone;
            Type t = pc.GetType();  // exact types, as sharelanes
            if (t == typeof(Ladder.LadderPortalComponent)) return LadderKeepCore.kLadder;
            if (t == typeof(StaircaseSpiral.StaircaseSpiralPortalComponent)) return LadderKeepCore.kSpiral;
            return LadderKeepCore.kNone;
        }

        // true: the request is dropped (the game's replan after the climb stands in for it)
        static bool LkpKeep(object action, Sim sim, GameObject portal, bool load, bool animationStarted)
        {
            try
            {
                if (load || animationStarted || sim == null) return false;
                int kind = LkpKind(portal);
                if (kind == LadderKeepCore.kNone) return false;
                SflUse u;
                bool approaching = sSflUseOf.TryGetValue(sim.ObjectId.Value, out u) && u.Action == action && !u.Done && u.TAsk < 0f && u.LaneA != u.LaneB;
                bool near = false;
                float age = -1f;
                if (approaching)
                {
                    Vector3 d = sim.Position - u.LaneA;
                    near = LadderKeepCore.Near(d.x, d.y, d.z, Instantiator.kClipPortalNear);
                    age = SflNow() - u.T0;
                }
                bool spiral = kind == LadderKeepCore.kSpiral;
                int r = LadderKeepCore.Decide(kind, load, animationStarted, approaching, portal.HasBeenDestroyed, near, age, Instantiator.kLadderKeepMinutes,
                    ShortcutOn(spiral ? "spiralkeep" : "ladderkeep"), ShlScope(sim, ShortcutOn(spiral ? "spiralkeephh" : "ladderkeephh")));
                if (r == LadderKeepCore.kPass) return false;
                int[] c = PatchCounters();
                if (r == LadderKeepCore.kKeep) c[spiral ? kLkpSpiKept : kLkpKept]++;
                else if (r == LadderKeepCore.kWould) c[spiral ? kLkpSpiWould : kLkpWould]++;
                else if (r == LadderKeepCore.kExempt) c[kLkpExempt]++;
                else if (r == LadderKeepCore.kFar) c[kLkpFar]++;
                else if (r == LadderKeepCore.kOld) c[kLkpOld]++;
                if (r == LadderKeepCore.kKeep || r == LadderKeepCore.kWould)
                {
                    sLkpLast = (r == LadderKeepCore.kKeep ? "kept " : "would keep ") + u.Kind + " approach of " + sim.FullName + " " + ShlWho(sim) + ", "
                        + (sim.Position - u.LaneA).Length().ToString("0.0") + " m from the lane start, " + age.ToString("0.00") + " s in";
                    if (ShortcutOn("stairtimelog") && sSflCap.Take(System.Environment.TickCount)) DiagLine("ladderkeep: " + sLkpLast);
                }
                return r == LadderKeepCore.kKeep;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kLkpErrors]++; return false; }
        }

        public class LkpHook : PortalAnimateThroughAction
        {
            public void ForceHook(bool load)
            {
                if (LkpKeep(this, mRoutingSim, mPortalObject, load, AnimationStarted)) return;
                ForceOrig(load);
            }
            public void ForceOrig(bool load) { }  // receives PortalAnimateThroughAction.ForceReplan's original body
        }

        static string LkpCounters()
        {
            int[] c = PatchCounters();
            return "ladderkeep: replan requests during a ladder approach kept for after the climb " + c[kLkpKept] + " (would, off " + c[kLkpWould]
                + "), spiral stairs " + c[kLkpSpiKept] + " (would, off " + c[kLkpSpiWould] + "), exempt " + c[kLkpExempt] + ", too far from the lane start (over "
                + Instantiator.kClipPortalNear.ToString("0.0") + " m) " + c[kLkpFar] + ", approach older than " + Instantiator.kLadderKeepMinutes.ToString("0") + " sim-min "
                + c[kLkpOld] + ", errors " + c[kLkpErrors] + "; ladder / spiral uses timed in parts " + c[kLkpSplit] + "; " + GlMembers(sLkpMissing)
                + (sLkpLast.Length > 0 ? "; last: " + sLkpLast : "");
        }

        // LadderKeepCheck result: the counters. run: the rules with controls.
        public static object LadderKeepCheck(string what)
        {
            try
            {
                if (what == null || what == "result") return LkpCounters();
                if (what == "run")
                {
                    const int L = LadderKeepCore.kLadder, S = LadderKeepCore.kSpiral;
                    float w, l, cl;
                    LadderKeepCore.Split(10f, 11f, 11.5f, 18f, out w, out l, out cl);
                    bool ok = LadderKeepCore.Decide(L, false, false, true, false, true, 1f, 10f, true, true) == LadderKeepCore.kKeep
                        && LadderKeepCore.Decide(S, false, false, true, false, true, 1f, 10f, true, true) == LadderKeepCore.kKeep
                        && LadderKeepCore.Decide(LadderKeepCore.kNone, false, false, true, false, true, 1f, 10f, true, true) == LadderKeepCore.kPass
                        && LadderKeepCore.Decide(L, true, false, true, false, true, 1f, 10f, true, true) == LadderKeepCore.kPass
                        && LadderKeepCore.Decide(L, false, true, true, false, true, 1f, 10f, true, true) == LadderKeepCore.kPass
                        && LadderKeepCore.Decide(L, false, false, true, false, false, 1f, 10f, true, true) == LadderKeepCore.kFar
                        && LadderKeepCore.Decide(L, false, false, true, false, true, 11f, 10f, true, true) == LadderKeepCore.kOld
                        && LadderKeepCore.Decide(L, false, false, true, false, true, 1f, 10f, false, true) == LadderKeepCore.kWould
                        && LadderKeepCore.Decide(L, false, false, true, false, true, 1f, 10f, true, false) == LadderKeepCore.kExempt
                        && LadderKeepCore.Near(1f, 0f, 1f, 1.5f) && !LadderKeepCore.Near(1.2f, 0f, 1.2f, 1.5f) && !LadderKeepCore.Near(0f, 3f, 0f, 1.5f)
                        && w == 1f && l == 0.5f && cl == 6.5f;
                    return "LadderKeepCheck run: rules " + (ok ? "ok" : "WRONG") + ", switch ladderkeep " + (ShortcutOn("ladderkeep") ? "on" : "off") + ", ladderkeephh "
                        + (ShortcutOn("ladderkeephh") ? "on" : "off") + ", spiralkeep " + (ShortcutOn("spiralkeep") ? "on" : "off") + ", spiralkeephh "
                        + (ShortcutOn("spiralkeephh") ? "on" : "off") + "; " + LkpCounters();
                }
                return "LadderKeepCheck: result | run";
            }
            catch (ResetException) { throw; }
            catch (Exception e) { return "LadderKeepCheck: " + e.GetType().Name + ": " + e.Message; }
        }
    }
}
