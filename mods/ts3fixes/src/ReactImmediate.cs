using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/3200: two EA type tests that can never be true, both meant to exempt immediate interactions.
    //
    // reactimmediate (tuning kReactImmediate, ON). [verified, decompiled ReactionBroadcaster.InitInteraction]
    //   EA sets mUseScoring when a side's pair "is not IImmediateInteraction", but tests the InteractionObjectPair, which
    //   never implements that interface (only interaction instances do). So RequiresScoring is true for every broadcaster
    //   with an interaction, and Autonomy.RespondToEvent pushes a reaction only when CalculateScore > 0. An untuned
    //   immediate definition has no Tradeoff and scores 0: the sponge-bath disgust broadcaster (Sink PushDisgusted /
    //   UnPauseDisgusted, both [DoesntRequireTuning], no ITUN) never reaches an onlooker. With RequiresScoring false,
    //   RespondToEvent skips the score and ConsiderPerformingReaction runs an immediate instance through
    //   ImmediateInteractionTask (no interrupt). Fix: a post hook on InitInteraction sets mUseScoring from the definitions:
    //   scoring is needed when a side's definition is not an IImmediateInteractionDefinition (EA's evident rule).
    //   Counters: [32800] would (switch off: a broadcaster EA would score although every side is immediate), [32801]
    //   set to no scoring, [32802] errors.
    //
    // neatimmediate (tuning kNeatImmediate, ON). [verified, decompiled InteractionDefinitionUtilities.SpecialCaseTooltipTests]
    //   For a Neat actor and a visually dirty target, EA lets through definitions that "are IImmediateInteraction" or
    //   INeatUsableWhileObjectIsDirty, else greys the item out (Special_Tooltip_Dirty). The tested object is the
    //   definition, which implements IImmediateInteractionDefinition, never IImmediateInteraction, so every immediate
    //   item on a dirty object is greyed out for Neat Sims, and fails the same way for autonomy (base
    //   InteractionDefinition.Test calls this for every test). Fix: a wrapper that turns that one answer into Pass when the
    //   definition is an IImmediateInteractionDefinition. Counters: [32803] would (switch off), [32804] passed, [32805] errors.
    //
    // A whole-tree sweep for type tests that can never be true (scratch rule impossible_is: an InteractionObjectPair or a
    // definition tested for an interface only interaction instances implement, or the reverse) finds only these three
    // sites (InitInteraction twice, SpecialCaseTooltipTests once). Check: ReactImmediateChecks.cs.
    public static partial class Fixes
    {
        const int kRiWould = 32800, kRiFixed = 32801, kRiErrors = 32802, kNiWould = 32803, kNiFixed = 32804, kNiErrors = 32805;
        static FieldInfo sRiUseScoring;

        static void ApplyReactImmediate()
        {
            if (ShortcutOn("reactimmediate"))
            {
                sRiUseScoring = typeof(ReactionBroadcaster).GetField("mUseScoring", kInstAll);
                if (sRiUseScoring == null) AppliedLog().Add("ReactImmediate: mUseScoring not found, not patched");
                else Patch(typeof(ReactionBroadcaster), "InitInteraction", new Type[] { typeof(IGameObject), typeof(InteractionDefinition), typeof(InteractionDefinition), typeof(Overlay), typeof(Overlay) },
                    typeof(RiHook), "InitHook", "InitOrig");
            }
            if (ShortcutOn("neatimmediate"))
                Patch(typeof(InteractionDefinitionUtilities), "SpecialCaseTooltipTests", new Type[] { typeof(InteractionDefinition), typeof(Sim), typeof(IGameObject), typeof(InteractionInstanceParameters), typeof(GreyedOutTooltipCallback).MakeByRefType() },
                    typeof(RiHook), "NeatHook", "NeatOrig");
        }

        // Pure: does a broadcaster with these sides need scoring? EA's rule, applied to the definitions: yes when a present
        // side is not immediate. No side at all: no scoring (EA's field default).
        internal static bool RiNeedsScoring(InteractionDefinition enter, InteractionDefinition exit)
        {
            return (enter != null && !(enter is IImmediateInteractionDefinition)) || (exit != null && !(exit is IImmediateInteractionDefinition));
        }

        // Pure: neatimmediate's answer. EA's result stays unless it is the dirty refusal of an immediate definition.
        internal static bool NiPasses(InteractionTestResult ea, InteractionDefinition def)
        {
            return ea == InteractionTestResult.Special_Tooltip_Dirty && def is IImmediateInteractionDefinition;
        }

        public class RiHook
        {
            public void InitHook(IGameObject interactionTarget, InteractionDefinition onEnterInteraction, InteractionDefinition onExitInteraction, Overlay onEnterOverlay, Overlay onExitOverlay)
            {
                InitOrig(interactionTarget, onEnterInteraction, onExitInteraction, onEnterOverlay, onExitOverlay);
                try
                {
                    ReactionBroadcaster b = (ReactionBroadcaster)(object)this;
                    bool want = RiNeedsScoring(onEnterInteraction, onExitInteraction);
                    if (b.RequiresScoring == want) return;
                    int[] c = PatchCounters();
                    if (!ShortcutOn("reactimmediate")) { c[kRiWould]++; return; }
                    sRiUseScoring.SetValue(b, want);
                    c[kRiFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRiErrors]++; }
            }
            public void InitOrig(IGameObject interactionTarget, InteractionDefinition onEnterInteraction, InteractionDefinition onExitInteraction, Overlay onEnterOverlay, Overlay onExitOverlay) { } // receives ReactionBroadcaster.InitInteraction's body

            public static InteractionTestResult NeatHook(InteractionDefinition interactionDefinition, Sim actor, IGameObject target, InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                InteractionTestResult r = NeatOrig(interactionDefinition, actor, target, parameters, ref greyedOutTooltipCallback);
                if (r != InteractionTestResult.Special_Tooltip_Dirty) return r; // the hot path: one compare
                try
                {
                    if (!NiPasses(r, interactionDefinition)) return r;
                    int[] c = PatchCounters();
                    if (!ShortcutOn("neatimmediate")) { c[kNiWould]++; return r; }
                    greyedOutTooltipCallback = null;
                    c[kNiFixed]++;
                    return InteractionTestResult.Pass;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kNiErrors]++; return r; }
            }
            public static InteractionTestResult NeatOrig(InteractionDefinition interactionDefinition, Sim actor, IGameObject target, InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return InteractionTestResult.Pass; } // receives SpecialCaseTooltipTests's body
        }
    }
}
