using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // outfitwaitcap (tuning kOutfitWaitCap, default off; docs/2088). Five transform interactions wait for the transform
    // outfit with DoLoop(ExitReason.Default, IdleUntilOutfitIsReady) and nothing else ends the wait [verified, decompiled]:
    // OccultWerewolf+TransformationBase.Run (werewolf / human), Sim+ApplyZombieEffect.Run, Sim+BeReanimatedSolo.Run,
    // Sim+BotFanBase.Run (robot form) and MagicWand+CastToadify.AdditionalInteractionPreparation (the caster waits for the
    // target's outfit). Readiness comes only from BuffTransformationInstance.GenerateAndApplyTransformOutfit, a
    // OneShotFunctionTask that skips the callback when GenerateTransformOutfit returns false (current outfit or uniform not
    // valid, no uniform name) and throws when TargetSim.CreatedSim is null; a buff re-addition never starts the task
    // (docs/2087). The forced feral werewolf change (ForceTransformation) and the zombie rises cannot be cancelled by the
    // player, so the Sim idles until a reset.
    // Fix: one shared cap for the five loop functions. When EA's own loop function has not ended the wait after
    // OwcCore.CapSimMinutes sim minutes and OwcCore.CapRealMs real ms, the waiter gets ExitReason.Canceled: every one of
    // the five already handles Canceled after the loop as its failure path (CancelTransformedOutfitSwap: the pending swap
    // is aborted and the unapplied transform buff removed, so the Sim keeps the outfit it wears). The zombie rise had
    // hidden the Sim, so the cut makes it visible again. No teleport, no save change, every Sim (an EA bug fix; CLAUDE.md
    // household rule); a player's transform order ends only the way EA ends it on cancel.
    // Hooks are swapped at every load (repro-1221: the off path counts would); the runtime switch decides per call.
    // Counters [9991-9995]: waits cut (on) / waits over the cap with the switch off (would, once per wait) / zombie risers
    //   made visible at a cut / errors / spare.
    public static partial class Fixes
    {
        sealed class OwcWait { public int Start; public bool Counted; }
        static readonly Dictionary<InteractionInstance, OwcWait> sOwcWaits = new Dictionary<InteractionInstance, OwcWait>();

        static void ApplyOutfitWaitCap()
        {
            // swapped whatever the switch at load (repro-1221): with it off the hooks only time the wait and count would
            Type zombie = typeof(Sim).GetNestedType("ApplyZombieEffect", kNestedAll);
            if (zombie == null) AppliedLog().Add("outfitwaitcap: Sim+ApplyZombieEffect not found, that wait not capped");
            Patch(typeof(OccultWerewolf.TransformationBase), "IdleUntilOutfitIsReady", typeof(OwcWolfHook), "IdleHook", "IdleOrig");
            if (zombie != null) Patch(zombie, "IdleUntilOutfitIsReady", typeof(OwcZombieHook), "IdleHook", "IdleOrig");
            Patch(typeof(Sim.BeReanimatedSolo), "IdleUntilOutfitIsReady", typeof(OwcRiseHook), "IdleHook", "IdleOrig");
            Patch(typeof(Sim.BotFanBase), "IdleUntilOutfitIsReady", typeof(OwcBotHook), "IdleHook", "IdleOrig");
            Patch(typeof(MagicWand.CastToadify), "IdleUntilOutfitIsReady", typeof(OwcToadHook), "IdleHook", "IdleOrig");
        }

        const BindingFlags kNestedAll = BindingFlags.Public | BindingFlags.NonPublic;

        public class OwcWolfHook
        {
            public void IdleHook(StateMachineClient smc, InteractionInstance.LoopData loopData) { IdleOrig(smc, loopData); OwcStep((object)this as InteractionInstance, loopData, false); }
            public void IdleOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }  // receives OccultWerewolf+TransformationBase.IdleUntilOutfitIsReady
        }
        public class OwcZombieHook
        {
            public void IdleHook(StateMachineClient smc, InteractionInstance.LoopData loopData) { IdleOrig(smc, loopData); OwcStep((object)this as InteractionInstance, loopData, false); }
            public void IdleOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }  // receives Sim+ApplyZombieEffect.IdleUntilOutfitIsReady
        }
        public class OwcRiseHook
        {
            public void IdleHook(StateMachineClient smc, InteractionInstance.LoopData loopData) { IdleOrig(smc, loopData); OwcStep((object)this as InteractionInstance, loopData, true); }
            public void IdleOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }  // receives Sim+BeReanimatedSolo.IdleUntilOutfitIsReady
        }
        public class OwcBotHook
        {
            public void IdleHook(StateMachineClient smc, InteractionInstance.LoopData loopData) { IdleOrig(smc, loopData); OwcStep((object)this as InteractionInstance, loopData, false); }
            public void IdleOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }  // receives Sim+BotFanBase.IdleUntilOutfitIsReady
        }
        public class OwcToadHook
        {
            public void IdleHook(StateMachineClient smc, InteractionInstance.LoopData loopData) { IdleOrig(smc, loopData); OwcStep((object)this as InteractionInstance, loopData, false); }
            public void IdleOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }  // receives MagicWand+CastToadify.IdleUntilOutfitIsReady
        }

        // After EA's loop function: ends the wait at the cap (on) or counts it once (off). hidden: the waiter was made
        // invisible by its interaction before the wait (the zombie rise), so a cut shows it again.
        static void OwcStep(InteractionInstance ia, InteractionInstance.LoopData loopData, bool hidden)
        {
            try
            {
                Sim actor = ia != null ? ia.InstanceActor as Sim : null;
                if (actor == null) return;
                bool ready = actor.HasExitReason(ExitReason.StageComplete);
                OwcWait w;
                if (!sOwcWaits.TryGetValue(ia, out w))
                {
                    if (ready) return;
                    if (sOwcWaits.Count >= 32) OwcPrune();
                    w = new OwcWait(); w.Start = System.Environment.TickCount; sOwcWaits[ia] = w;
                }
                int d = OwcCore.Decide(ShortcutOn("outfitwaitcap"), ready, loopData.mLifeTime, unchecked(System.Environment.TickCount - w.Start), w.Counted);
                if (ready) { sOwcWaits.Remove(ia); return; }
                if (d == OwcCore.Would) { w.Counted = true; PatchCounters()[9992]++; return; }
                if (d != OwcCore.Cut) return;
                sOwcWaits.Remove(ia);
                PatchCounters()[9991]++;
                if (hidden) { actor.SetOpacity(1f, 0f); PatchCounters()[9993]++; }
                actor.AddExitReason(ExitReason.Canceled);  // the interaction's own Canceled branch ends it (EA's failure path)
            }
            catch (Exception) { PatchCounters()[9994]++; }
        }

        // Drops waits whose interaction is no longer its Sim's current one (ended, reset or cancelled before the cap).
        static void OwcPrune()
        {
            List<InteractionInstance> gone = new List<InteractionInstance>();
            foreach (InteractionInstance ia in sOwcWaits.Keys)
            {
                Sim s = ia.InstanceActor as Sim;
                if (s == null || s.HasBeenDestroyed || s.CurrentInteraction != ia) gone.Add(ia);
            }
            foreach (InteractionInstance ia in gone) sOwcWaits.Remove(ia);
        }
    }
}
