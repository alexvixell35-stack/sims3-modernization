using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // ordernowhine (docs/12618), ON by default. No tuning change, nothing new in a save.
    // [verified, decompiled] Sim.DoInteraction runs IdleManager.DistressIdle before every queued action that is not MustRun, Prioritized or a continuation.
    // DistressIdle plays the very hungry / tired / needs the toilet / heartbroken animation to its end, so an order of the player waits for it. The two callers play through
    // IdleAnimationTrack.PlayRandomAnimation, which runs only when there is something to play: that is the method hooked here.
    // While the head of the queue is an order, a complaint is not started. Its track is tried again a few minutes later.
    public static partial class Fixes
    {
        const int kOnwWould = 120992;  // would / done / errors
        const float kOnwAgain = 3f;    // sim minutes until a held complaint is tried again
        static Sim sOnwTestSim;        // harness only: the Sim of the check
        static long sOnwTestTicks;     // harness only: ticks an order of that Sim waited in a complaint

        static bool OnwOrderWaits(Sim s)
        {
            if (s == null || s.InteractionQueue == null) return false;
            InteractionInstance head = s.InteractionQueue.GetHeadInteraction();
            return head != null && !head.Autonomous && !head.Cancelled && head.GetPriority().Level == InteractionPriorityLevel.UserDirected;
        }

        static bool OnwHold(object track, Sim s)
        {
            try
            {
                if (((IdleAnimationTrack)track).Count == 0 || !OnwOrderWaits(s)) return false;
                PatchCounters()[kOnwWould]++;
                if (!ShortcutOn("ordernowhine")) return false;
                TimedIdleAnimationTrack t = track as TimedIdleAnimationTrack;
                if (t != null) t.ResetTimer(kOnwAgain);
                PatchCounters()[kOnwWould + 1]++;
                return true;
            }
            catch (Exception) { PatchCounters()[kOnwWould + 2]++; return false; }
        }

        class OnwPlayHook
        {
            public bool PlayHook(Sim sim, bool isDistressIdle)
            {
                if (OnwHold(this, sim)) return false;
                if (sim == null || sim != sOnwTestSim) return PlayOrig(sim, isDistressIdle);
                long from = SimClock.CurrentTicks;
                bool order = OnwOrderWaits(sim), played = PlayOrig(sim, isDistressIdle);
                if (order) sOnwTestTicks += SimClock.CurrentTicks - from;
                return played;
            }
            public bool PlayOrig(Sim sim, bool isDistressIdle) { return false; } // receives IdleAnimationTrack.PlayRandomAnimation
        }

        static void ApplyOrderNoWhine()
        {
            Patch(typeof(IdleAnimationTrack), "PlayRandomAnimation", new Type[] { typeof(Sim), typeof(bool) }, typeof(OnwPlayHook), "PlayHook", "PlayOrig");
            AppliedLog().Add("ordernowhine: a complaint waits until the order of the player is done (docs/12618)");
        }
    }
}
