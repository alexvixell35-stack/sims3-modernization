using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;

namespace Ts3Fixes
{
    // fanaskbusy (docs/2093): a fan no longer ends what the player told a celebrity to do. [verified, decompiled]
    // Celebrity.DoPositiveReaction gives a fan who sees a celebrity of level 4 or 5 the social "Ask for Autograph" with priority
    // High. SocialInteraction.CreateSocialB gives the celebrity's side the same priority, and
    // InteractionQueue.RemoveLowerPriorityInteractions then cancels every lower order in the celebrity's queue, an order of the
    // player (UserDirected) too: a Sim at an eating contest leaves the table before it starts. Fix: while the celebrity has an
    // order of the player, "Ask for Autograph" is not one of the reactions a fan can have
    // (CelebrityManager.ReactionToCelebrityTypeTest). The fan is star-struck or takes a photo instead, and a fan who is already
    // on the way finds the test false. A celebrity who is free is asked as before.
    // Counters: [56058] asks held back, [56059] seen with the switch off.
    public static partial class Fixes
    {
        static readonly FieldInfo sFabOwner = typeof(CelebrityManager).GetField("mOwner", kInstAll);

        static void ApplyFanAskBusy()
        {
            if (sFabOwner == null) { AppliedLog().Add("fanaskbusy: CelebrityManager.mOwner not found, not patched"); return; }
            Patch(typeof(CelebrityManager), "ReactionToCelebrityTypeTest", new Type[] { typeof(int) }, typeof(FabHook), "TypeHook", "TypeOrig");
        }

        // Does the celebrity do, or wait to do, something the player ordered? The other half of a social is not such an order.
        static bool FabOrdered(object manager)
        {
            SimDescription d = sFabOwner.GetValue(manager) as SimDescription;
            Sim s = d == null ? null : d.CreatedSim;
            if (s == null || !s.IsSelectable || s.InteractionQueue == null) return false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i != null && !i.Autonomous && i.GetPriority().Level == InteractionPriorityLevel.UserDirected && !(i is SocialInteractionB)) return true;
            return false;
        }

        public class FabHook
        {
            public bool TypeHook(int i)
            {
                if (!TypeOrig(i)) return false;
                if (CelebrityManager.sEp3ReactionsToCelebrities[i] != Celebrity.ReactionToCelebrity.Ep3AskForAutograph || !FabOrdered(this)) return true;
                if (!ShortcutOn("fanaskbusy")) { PatchCounters()[56059]++; return true; }
                PatchCounters()[56058]++;
                return false;
            }
            public bool TypeOrig(int i) { return false; }  // receives CelebrityManager.ReactionToCelebrityTypeTest(int)
        }
    }
}
