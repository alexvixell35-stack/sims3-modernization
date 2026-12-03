using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;

namespace Ts3Fixes
{
    // snowcatchnosm (local 2026-12-03, tuning kSnowCatchNoSm, default off).
    // [verified, decompiled] In a snowball / water balloon fight the thrower makes the target's catch interaction and
    // hands it a state machine: "snowWaterFightCatch.mCurrentStateMachine = currentInteraction.mCurrentStateMachine",
    // the machine of whatever interaction the target is running, which can be null. SnowWaterFightCatch.Run goes to
    // TryPushWaitInteraction when it has no linked interaction or its sync does not start. There, when the Sim has an
    // exit reason other than Finished, EA's quit branch runs AnimateSim("Idle"), AnimateSim("Exit") and
    // Target.QuitFight(Actor). InteractionInstance.AnimateSim is mCurrentStateMachine.RequestState("x", state) with no
    // null test, so with no machine the first clip throws a NullReferenceException and QuitFight never runs: the Sim keeps
    // its player slot in the fight.
    // [verified, the script error of a Bridgeport apartment natural run 2026-12-01] NullReferenceException in
    // InteractionInstance.AnimateSim < SnowWaterFightCatch.TryPushWaitInteraction < SnowWaterFightCatch.Run, twice for
    // one NPC one sim minute apart.
    // [inferred] How the machine got null (the target was not in the fight's wait interaction when the throw was made).
    // Fix: in front of TryPushWaitInteraction, with no state machine and an exit reason other than Finished (EA's own
    // test for the quit branch), the hook runs that branch without the two clips: Target.QuitFight(Actor), return false.
    // Every other call runs EA's code unchanged.
    // Household: an EA bug fix for every Sim: results change only where EA throws, and the Sim leaves the fight the way
    // EA's branch makes it leave (QuitFight frees the slot and pushes EA's route away).
    // Not covered: with no machine and only Finished, EA's own push of the wait can still fail and reach the same clips;
    // and the two other AnimateSim("Idle") sites in SnowWaterFightCatch.Run (the SimBot short-out and the end of Run).
    // Counters [2758] quits without the clips (no state machine), [2759] seen with the switch off (EA throws).
    public static partial class Fixes
    {
        const int cScn = 2758;
        static readonly MethodInfo sScnQuit = typeof(SnowWaterFight).GetMethod("QuitFight", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(Sim) }, null);

        static void ApplySnowCatchNoSm()
        {
            Patch(typeof(SnowWaterFight.SnowWaterFightCatch), "TryPushWaitInteraction", typeof(SnowCatchNoSmHook), "TryPushHook", "TryPushOrig");
        }

        // true: EA's quit branch (no wait is pushed) with no state machine, where AnimateSim("Idle") throws
        internal static bool ScnNoClips(bool machine, bool onlyFinished) { return !machine && !onlyFinished; }

        public class SnowCatchNoSmHook : SnowWaterFight.SnowWaterFightCatch
        {
            public bool TryPushHook()
            {
                bool hit = false;
                try { hit = sScnQuit != null && Actor != null && Target != null && ScnNoClips(mCurrentStateMachine != null, Actor.OnlyHasExitReason(ExitReason.Finished)); }
                catch (Exception) { hit = false; }  // EA runs as before
                if (!hit) return TryPushOrig();
                if (!ShortcutOn("snowcatchnosm")) { PatchCounters()[cScn + 1]++; return TryPushOrig(); }
                PatchCounters()[cScn]++;
                sScnQuit.Invoke(Target, new object[] { Actor });  // EA's own branch without the two clips (QuitFight is protected)
                return false;
            }
            public bool TryPushOrig() { return false; } // receives SnowWaterFightCatch.TryPushWaitInteraction's original body
        }

        // repro snowcatchnosm-check: the decision with controls (read-only), the hook's live path, and the counters
        public static object SnowCatchNoSmCheck(string what)
        {
            bool f = false, c = false;
            try { f = ScnNoClips(false, false); c = !ScnNoClips(true, false) && !ScnNoClips(false, true) && !ScnNoClips(true, true); } catch (Exception) { }
            return B12Check(what, "snowcatchnosm", cScn, new string[] { "quit without the clips (no state machine)", "no state machine (switch off)" },
                CkLive("snowcatchnosm"), "no state machine, leaving: QuitFight without the clips", f, "a state machine, or only Finished: EA's code", c);
        }
    }
}
