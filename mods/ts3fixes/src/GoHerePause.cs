using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // goherepause (docs/2984), on by default. A group that sets out together picks up its toddlers and pets first; then the next step is
    // ordered and the leader's route is planned again. The game does that in the end callback of the leader's own step, and
    // GoHereWithSituation.RunInteraction calls that callback from a "finally" block, where a script may not sleep: the whole plan runs in
    // one go. [measured, Icopolis: 30-171 ms, 13 in two hours of logged plans]
    // A step that ended without an error now calls the same callback after the block, so the plan can wait for its job like any other plan.
    // While it waits the group can break up (a Sim deleted, the trip called off): Leader and Owner are null then, and the next step is left out.
    public static partial class Fixes
    {
        static readonly int kSwGoHerePause = SwSlot("goherepause");
        static int sGhpEnds, sGhpGone;

        static void ApplyGoHerePause()
        {
            Patch(typeof(GoHereWithSituation), "RunInteraction", new Type[] { typeof(InteractionInstance), typeof(Sim) }, typeof(GhpRunHook), "RunHook", "RunOrig");
            Patch(typeof(GoHereWithSituation), "ReserveFollowers", Type.EmptyTypes, typeof(GhpStateHook), "ReserveHook", "ReserveOrig");
            Patch(typeof(GoHereWithSituation), "GoToNextState", new Type[] { typeof(GoHereWithSituation.ChildStates) }, typeof(GhpStateHook), "NextHook", "NextOrig");
        }

        static bool GhpGone(object o)
        {
            GoHereWithSituation s = o as GoHereWithSituation;
            if (s == null || s.Leader != null || s.Owner != null || !SwOn(kSwGoHerePause)) return false;
            sGhpGone++;
            return true;
        }

        // Check: reflect_call Ts3Fixes.Fixes.GoHerePauseCheck state
        public static string GoHerePauseCheck(string what) { return "goherepause: steps ended outside the block " + sGhpEnds + ", group gone while the plan ran " + sGhpGone; }

        public class GhpRunHook
        {
            public static void RunHook(InteractionInstance interaction, Sim actor)
            {
                if (!SwOn(kSwGoHerePause)) { RunOrig(interaction, actor); return; }
                Sims3.SimIFace.GreyedOutTooltipCallback tip = null;
                InteractionInstanceParameters p = interaction.GetInteractionParameters();
                if (interaction.IsTargetValid() && interaction.InteractionDefinition.Test(ref p, ref tip) == InteractionTestResult.Pass)
                {
                    bool ran = false, ok = false;
                    try
                    {
                        ok = interaction.RunInteractionWithoutCleanup();
                        ran = true;
                        sGhpEnds++;
                        if (ok) interaction.CallCallbackOnCompletion(actor);
                        else interaction.CallCallbackOnFailure(actor);
                    }
                    finally
                    {
                        if (!ran) interaction.CallCallbackOnFailure(actor);
                        interaction.Cleanup();
                    }
                }
                else
                {
                    actor.AddExitReason(ExitReason.RouteFailed);
                    interaction.CallCallbackOnFailure(actor);
                }
                if (actor.IsPet && interaction is Sims3.Gameplay.Socializing.SocialInteraction && actor.HasExitReason(ExitReason.Finished)) actor.RemoveExitReason(ExitReason.Finished);
                else actor.InteractionQueue.RemoveInteractionByRef(interaction);
            }
            public static void RunOrig(InteractionInstance interaction, Sim actor) { }   // receives GoHereWithSituation.RunInteraction
        }

        public class GhpStateHook
        {
            public void ReserveHook() { if (!GhpGone(this)) ReserveOrig(); }
            public void ReserveOrig() { }   // receives GoHereWithSituation.ReserveFollowers
            public void NextHook(GoHereWithSituation.ChildStates next) { if (!GhpGone(this)) NextOrig(next); }
            public void NextOrig(GoHereWithSituation.ChildStates next) { }   // receives GoHereWithSituation.GoToNextState
        }
    }
}
