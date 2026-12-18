using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;

namespace Ts3Fixes
{
    // moonzombie (tuning kMoonZombie, default off; docs/2087). Full-moon zombie spawn: the risen townie stays invisible, or
    // hangs in an outfit wait the player cannot cancel. [verified, decompiled]
    //  - Sim+BeReanimatedSolo.Run sets the Sim's opacity to 0 before BuffManager.AddTransformationElement(Zombie) and sets it
    //    back to 1 only in its zombie reveal (ShowZombie). When the add returns false (BuffTransformation.ShouldAdd: pregnant,
    //    AgeUp/AgeDown queued, outfit pending, DisallowClothesChange; or a higher-priority transform buff blocks it) Run ends
    //    with the Sim invisible, and Cleanup never restores it.
    //  - When the Sim already has the Zombie buff, AddBuff takes Buff.OnReAddition, which returns true: no OnAddition, so no
    //    outfit task and no ready callback, and DoLoop(ExitReason.Default, IdleUntilOutfitIsReady) never ends
    //    (CriticalNPCBehavior, cancellableByPlayer false).
    //  - LunarCycleManager.IsZombifiable (the hourly PossiblySpawnZombie pick) does not test IsZombie, though EA's own wave
    //    TriggerLunarEvents does (!IsZombie): a zombie the static sFullMoonZombies list does not hold is picked again.
    // Fix, three EA-intent parts, no teleport, no save change, every Sim (an EA bug fix; CLAUDE.md household rule):
    //  1. IsZombifiable refuses a Sim that is already a zombie, as TriggerLunarEvents does.
    //  2. BeReanimatedSolo.Run with the Zombie buff already on does nothing and returns false (the Sim is never hidden):
    //     this is the exit of the endless outfit wait that 1. leaves to other callers.
    //  3. After Run (any end, a throw included), a Sim whose zombie reveal never ran gets opacity 1 back.
    // The outfit wait for an outfit that never arrives (a failed outfit build) is capped by outfitwaitcap (docs/2088).
    // Hooks install only when kMoonZombie is True at load; the runtime switch decides per call.
    // Counters [9985-9990]: refused picks (on) / already-zombie rises skipped (on) / Sims made visible again (on) /
    //   would (off, any of the three) / errors / spare.
    public static partial class Fixes
    {
        static FieldInfo sMzBuffInst;

        static void ApplyMoonZombie()
        {
            if (!Instantiator.kMoonZombie) return;
            sMzBuffInst = typeof(Sim.BeReanimatedSolo).GetField("mTransformationBuffInst", kInstAll);
            if (sMzBuffInst == null) { AppliedLog().Add("moonzombie: BeReanimatedSolo.mTransformationBuffInst not found, not patched"); return; }
            Patch(typeof(LunarCycleManager), "IsZombifiable", typeof(MzPickHook), "PickHook", "PickOrig");
            Patch(typeof(Sim.BeReanimatedSolo), "Run", typeof(MzRiseHook), "RunHook", "RunOrig");
        }

        public class MzPickHook
        {
            public static bool PickHook(SimDescription simdesc)
            {
                int d = MzCore.Ea;
                try { d = MzCore.Pick(ShortcutOn("moonzombie"), simdesc != null && simdesc.IsZombie); }
                catch (Exception) { PatchCounters()[9989]++; }
                if (d == MzCore.Act) { PatchCounters()[9985]++; return false; }
                if (d == MzCore.Would) PatchCounters()[9988]++;
                return PickOrig(simdesc);
            }
            public static bool PickOrig(SimDescription simdesc) { return false; }  // receives LunarCycleManager.IsZombifiable
        }

        public class MzRiseHook
        {
            public bool RunHook()
            {
                Sim.BeReanimatedSolo ia = (object)this as Sim.BeReanimatedSolo;
                bool on = ShortcutOn("moonzombie");
                Sim actor = ia != null ? ia.Actor : null;
                int start = MzCore.Ea;
                try { start = MzCore.Start(on, actor != null && actor.BuffManager != null && actor.BuffManager.HasElement(BuffNames.Zombie)); }
                catch (Exception) { PatchCounters()[9989]++; }
                if (start == MzCore.Act) { PatchCounters()[9986]++; return false; }
                if (start == MzCore.Would) PatchCounters()[9988]++;
                try { return RunOrig(); }
                finally { MzAfterRun(ia, actor, on); }
            }
            public bool RunOrig() { return false; }  // receives Sim+BeReanimatedSolo.Run
        }

        // The reveal ran when the buff instance Run kept had its effects applied (ShowZombie -> ApplyTransformedOutfitSwap).
        static void MzAfterRun(Sim.BeReanimatedSolo ia, Sim actor, bool on)
        {
            try
            {
                if (actor == null || actor.HasBeenDestroyed) return;
                BuffTransformation.BuffTransformationInstance bi = sMzBuffInst.GetValue(ia) as BuffTransformation.BuffTransformationInstance;
                int d = MzCore.AfterRun(on, bi != null && bi.EffectsApplied);
                if (d == MzCore.Act) { actor.SetOpacity(1f, 0f); PatchCounters()[9987]++; }
                else if (d == MzCore.Would) PatchCounters()[9988]++;
            }
            catch (Exception) { PatchCounters()[9989]++; }
        }
    }
}
