using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Roles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Two EA bugs (docs/12671), each ON by default. No tuning change, nothing new in a save. Counters are would / fixed / errors.
    //
    //   breathend    [121730-121732] the asked Sim wins a breath-holding contest although the loser has left the pool
    //   picnicplate  [121740-121742] a hungry Sim who serves a picnic basket on a picnic table takes a plate (hook: PicnicCamera.cs)
    public static partial class Fixes
    {
        const int kBhe = 121730, kPpl = 121740;
        static readonly Type sBheType = typeof(Pool).GetNestedType("HoldBreath", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sBheCount = sBheType == null ? null : sBheType.GetField("mActorLoopCount", kInstAll),
            sBheLoops = sBheType == null ? null : sBheType.GetField("LoopCount", kInstAll),
            sBheWinner = sBheType == null ? null : sBheType.GetField("IsWinner", kInstAll),
            sBheX = sBheType == null ? null : sBheType.GetField("IsX", kInstAll);

        static void ApplyTreats()
        {
            ApplyBreathEnd();
        }

        // ---- breathend -----------------------------------------------------------------------------------------------------

        static void ApplyBreathEnd()
        {
            if (sBheCount == null || sBheLoops == null || sBheWinner == null || sBheX == null)
            {
                AppliedLog().Add("breathend: not found: Pool.HoldBreath or one of its fields");
                return;
            }
            Patch(sBheType, "LoopCallback", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(BreathEndHook), "LoopHook", "LoopOrig");
        }

        public class BreathEndHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                Interaction<Sim, Sim> me = (Interaction<Sim, Sim>)(object)this;
                if (me.Actor.Posture is SwimmingInPool && me.Target != null && me.Target.Posture is SwimmingInPool) { LoopOrig(smc, ld); return; }
                if (!(bool)sBheWinner.GetValue(this) || (bool)sBheX.GetValue(this) || (int)sBheCount.GetValue(this) <= (int)sBheLoops.GetValue(this)) { LoopOrig(smc, ld); return; }
                int[] c = PatchCounters();
                if (!ShortcutOn("breathend")) { c[kBhe]++; LoopOrig(smc, ld); return; }
                try
                {
                    // EA's steps without the four water effects at the arms, which come from the swimming of both
                    me.SetParameter("XWinnerHoldBreath", false);
                    if (me.Actor.TraitManager.HasElement(TraitNames.Daredevil) || me.Actor.BuffManager.HasElement(BuffNames.Blizzard))
                        me.Actor.BuffManager.AddElement(BuffNames.AdrenalineRush, Origin.FromWinningHoldBreathContest);
                    c[kBhe + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kBhe + 2]++; }
                me.Actor.AddExitReason(ExitReason.StageComplete);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { } // receives Pool.HoldBreath.LoopCallback's original body
        }

        // ---- picnicplate ---------------------------------------------------------------------------------------------------

        // After Serve.Run (PcHook in PicnicCamera.cs). EA adds the plate of the blanket, which a table refuses.
        static void PplAfter(object serve, bool ok)
        {
            try
            {
                PicnicBasket.Serve s = (PicnicBasket.Serve)serve;
                Sim me = s.Actor;
                if (!ok || me == null || s.Target == null || s.Target.Table == null) return;
                if (!me.BuffManager.HasElement(BuffNames.Hungry) && !me.BuffManager.HasElement(BuffNames.VeryHungry) && !me.BuffManager.HasElement(BuffNames.Starving)) return;
                if (me.InteractionQueue.HasInteractionOfType(PicnicBasket.GrabPlate_PicnicTable.Singleton)) return;
                if (!ShortcutOn("picnicplate")) { PatchCounters()[kPpl]++; return; }
                InteractionInstance plate = PicnicBasket.GrabPlate_PicnicTable.Singleton.CreateInstance(s.Target, me, s.GetPriority(), s.Autonomous, true);
                PatchCounters()[me.InteractionQueue.AddNext(plate) ? kPpl + 1 : kPpl + 2]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPpl + 2]++; }
        }
    }
}
