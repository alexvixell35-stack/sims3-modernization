using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // horsejumpcb (tuning kHorseJumpCb, default off; docs/2089). HorseJump+RunJumpingCourse puts its PostPlanDelegate on the
    // static Route.PostPlanCallback for the run and removes it in Cleanup, after this loop [verified, decompiled]:
    //   foreach (ObjectGuid g in HorseJumps) GameObject.GetObject<HorseJump>(g).RemoveFromJumpCourse(Actor);
    // GetObject returns null for a course jump that was deleted or sold during the run, so Cleanup throws there: the callback
    // stays on the static delegate for the rest of the session (every route plan in the game calls the dead interaction's
    // PostPlanDelegate, which keeps it alive) and base.Cleanup (StandardExit, the mounted posture's end) never runs.
    // Fix: before EA's Cleanup, remove the run's callback (and clear mActiveRoute, so EA's own removal is skipped) and drop
    // the course jumps that no longer exist from HorseJumps, so EA's loop releases the others and reaches base.Cleanup.
    // Nothing else changes: no teleport, no save change, every Sim (an EA bug fix; CLAUDE.md household rule).
    // Hooks install only when kHorseJumpCb is True at load; the runtime switch decides per call.
    // Counters [9996-9999]: callbacks removed first (on) / missing jumps dropped (on) / would (off: a run with a held
    //   callback or a missing jump) / errors.
    public static partial class Fixes
    {
        static Type sHjcRun;
        static FieldInfo sHjcRoute, sHjcJumps;
        static MethodInfo sHjcPostPlan;

        static void ApplyHorseJumpCb()
        {
            if (!Instantiator.kHorseJumpCb) return;
            sHjcRun = typeof(HorseJump).GetNestedType("RunJumpingCourse", BindingFlags.Public | BindingFlags.NonPublic);
            if (sHjcRun != null)
            {
                sHjcRoute = sHjcRun.GetField("mActiveRoute", kInstAll);
                sHjcJumps = sHjcRun.GetField("HorseJumps", kInstAll);
                sHjcPostPlan = sHjcRun.GetMethod("PostPlanDelegate", kInstAll);
            }
            if (sHjcRun == null || sHjcRoute == null || sHjcJumps == null || sHjcPostPlan == null) { AppliedLog().Add("horsejumpcb: HorseJump+RunJumpingCourse members not found, not patched"); return; }
            Patch(sHjcRun, "Cleanup", typeof(HjcHook), "CleanupHook", "CleanupOrig");
        }

        public class HjcHook
        {
            public void CleanupHook()
            {
                HjcBefore(this);
                CleanupOrig();
            }
            public void CleanupOrig() { }  // receives HorseJump+RunJumpingCourse.Cleanup
        }

        static void HjcBefore(object ia)
        {
            try
            {
                bool active = sHjcRoute.GetValue(ia) != null;
                List<ObjectGuid> jumps = sHjcJumps.GetValue(ia) as List<ObjectGuid>;
                int missing = 0;
                if (jumps != null) foreach (ObjectGuid g in jumps) if (GameObject.GetObject<HorseJump>(g) == null) missing++;
                int d = HjcCore.Decide(ShortcutOn("horsejumpcb"), active, missing);
                if (d == HjcCore.Would) { PatchCounters()[9998]++; return; }
                if (d != HjcCore.Act) return;
                if (active)
                {
                    Route.PostPlanCallback = (Route.PostPlanDelegate)Delegate.Remove(Route.PostPlanCallback, Bind(typeof(Route.PostPlanDelegate), ia, sHjcPostPlan));
                    sHjcRoute.SetValue(ia, null);  // EA's Cleanup removes the callback only when mActiveRoute is set
                    PatchCounters()[9996]++;
                }
                if (missing > 0)
                {
                    jumps.RemoveAll(delegate (ObjectGuid g) { return GameObject.GetObject<HorseJump>(g) == null; });
                    PatchCounters()[9997] += missing;
                }
            }
            catch (Exception) { PatchCounters()[9999]++; }
        }
    }
}
