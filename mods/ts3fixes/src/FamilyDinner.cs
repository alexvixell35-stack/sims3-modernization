using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // familydinner (beyond EA, ON; homes of townspeople only): tuning kFamilyDinner; docs/12408.
    //
    // [verified, decompiled] Fridge_Have.Initialize makes a family-size meal when more than one member is at home, but the cook only
    // calls people when the order said "and call to meal", which free will never does. He eats alone, and hungry members cook again.
    // Now the end of such a meal (ServingContainerGroup.PushFollowUpEatOrPutDownAfterFinishedPreparation) adds EA's own Call To Meal
    // with our list: only members who are hungry by EA's own three moodlets and free (FdnFree).
    //
    // Counters: [119811] would (switch off), [119812] meals called, [119813] members called, [119814] errors.
    public static partial class Fixes
    {
        const int kFdnWould = 119811, kFdnMeals = 119812, kFdnMembers = 119813, kFdnErrors = 119814;

        static void ApplyFamilyDinner()
        {
            Patch(typeof(ServingContainerGroup), "PushFollowUpEatOrPutDownAfterFinishedPreparation", new Type[] { typeof(Sim) }, typeof(FdnHook), "EatHook", "EatOrig");
        }

        // EA's "hungry" (ServingContainerGroup.TryPushGrabAServingIfSimHungry).
        static bool FdnHungry(Sim s)
        {
            BuffManager b = s.BuffManager;
            return b != null && (b.HasElement(BuffNames.Hungry) || b.HasElement(BuffNames.VeryHungry) || b.HasElement(BuffNames.Starving));
        }

        // Awake, not in a talk, no order or duty in the queue, not eating or cooking, no work or school now.
        static bool FdnFree(Sim s)
        {
            if (s.IsSleeping || s.Conversation != null || s.InteractionQueue == null || s.IsHoldingAnything()) return false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i != null && (!i.Autonomous || i is EatHeldFood || i is ICookingInteraction || i is ServingContainerGroup.ServingContainerGroup_GrabAServing)) return false;
            CareerManager m = s.CareerManager;
            return m == null || !((m.Occupation != null && m.Occupation.ShouldBeAtWork()) || (m.School != null && m.School.ShouldBeAtWork()));
        }

        // The members to call; null = nobody, or not a meal of ours.
        static List<Sim> FdnList(ServingContainerGroup dish, Sim cook)
        {
            if (dish == null || cook == null || cook.Household == null || cook.LotCurrent == null || cook.LotCurrent != cook.LotHome || cook.Service != null || IsPlayerSim(cook)) return null;
            if (cook.HasExitReason(ExitReason.Canceled) || dish.CookingProcess == null || dish.CookingProcess.Destination != Recipe.MealDestination.SurfaceOrEat
                || dish.CookingProcess.FoodState == FoodCookState.Burnt || !dish.HasFoodLeft()) return null;
            List<Sim> list = null;
            foreach (Sim s in cook.Household.Sims)
            {
                if (s == null || s == cook || s.HasBeenDestroyed || s.LotCurrent != cook.LotCurrent || !s.IsHuman || !s.SimDescription.ChildOrAbove || IsPlayerSim(s)) continue;
                if (!FdnHungry(s) || !FdnFree(s)) continue;
                if ((s.SimDescription.IsGhost && !s.SimDescription.IsPlayableGhost) || !OccultImaginaryFriend.CanSimSocializeWithSim(cook, s)) continue;  // EA's rule for its own call
                if (list == null) list = new List<Sim>();
                list.Add(s);
            }
            return list;
        }

        static void FdnCall(ServingContainerGroup dish, Sim cook)
        {
            List<Sim> list = FdnList(dish, cook);
            if (list == null) return;
            int[] c = PatchCounters();
            if (!ShortcutOn("familydinner")) { c[kFdnWould]++; return; }
            // As EA does it for a called meal. The name must not be empty: storecalltomeal (#1344) knows the store's calls by that.
            string name = Localization.LocalizeString("Gameplay/Objects/CookingObjects/ServingContainerGroup/CallToMeal:CallFamily", new object[0]);
            InteractionInstance call = new ServingContainerGroup.CallToMeal.Definition(list, name, new string[0]).CreateInstance(dish, cook, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior), false, false);
            if (!cook.InteractionQueue.PushAsContinuation(call, true)) return;
            // The call gives the cook a plate too; the one EA has just queued for a hungry cook would be his second.
            foreach (InteractionInstance i in new List<InteractionInstance>(cook.InteractionQueue.InteractionList))
                if (i is ServingContainerGroup.ServingContainerGroup_GrabAServing && i.Target == dish) cook.InteractionQueue.CancelInteraction(i, false);
            c[kFdnMeals]++;
            c[kFdnMembers] += list.Count;
        }

        public class FdnHook
        {
            public void EatHook(Sim sim)
            {
                EatOrig(sim);
                try { FdnCall((ServingContainerGroup)(object)this, sim); }
                catch (ResetException) { throw; }
                catch (Exception e) { if (PatchCounters()[kFdnErrors]++ < 5) DiagLine("familydinner: error " + e.GetType().Name + ": " + e.Message); }
            }
            public void EatOrig(Sim sim) { } // receives ServingContainerGroup.PushFollowUpEatOrPutDownAfterFinishedPreparation's original header
        }
    }
}
