using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // mealcallgroup (tuning kMealCallGroup, default ON: EA intent plus "never override player orders"; docs/5700). Sibling of
    // mealcallbusy (docs/2810, same branch): the same busy rules, on the home group meal call instead of the resort buffet.
    //
    // [verified, decompiled ServingContainerGroup.PushFollowUpEatOrPutDownAfterFinishedPreparation / CallToMeal]
    // A group meal cooked with MealDestination.SurfaceAndCallToMeal ends with CallToMeal.GetCallToMealInteractionForEveryone
    // (every household Sim on the lot and every greeted guest; no sleep, queue or busy test) pushed on the cook, and
    // CallToMeal.Run then queues a UserDirected, non-autonomous GrabAServing with AddNext on every listed Sim. AddNext puts it
    // at the head (behind a locked head only), so it preempts what the Sim is doing. No player click reaches this path when
    // the cook is not selectable: ButlerSituation.ButlerCook.BeginCooking (more than one hungry member) and the roommate
    // "Make Meal" chore (SocialCallback, AskRoommateTo MakeMeal) both cook with SurfaceAndCallToMeal. So the butler's group
    // dinner gets sleeping children and adults out of bed, makes a Sim drop the homework or shower the player queued, and pulls
    // a visiting NPC out of a talk with the player's Sim.
    // Fix (switch on), only for a call whose cook is not selectable (a selectable cook's call stays EA's: the player chose to
    // serve), per listed Sim, before EA's Run:
    // - asleep: not called (it eats on its own later; the platter stays on the counter);
    // - an NPC talking with a selectable Sim: not called (mealcallbusy's rule, McbSocialWithPlayer);
    // - a Sim with a player order in its queue (a non-autonomous entry): EA's GrabAServing is queued behind it (Add, not
    //   AddNext), so the serving never jumps ahead of the player's orders;
    // - everyone else: EA's AddNext, unchanged.
    // EA's priority, interaction and list stay; nobody is added. Chains with storecalltomeal's swap of the same Run (that one
    // trims store calls, whose cook is selectable, so the two never act on one call).
    //
    // Counters: [47800] would (a Sim the rules would take out, runtime switch off), [47801] skipped (asleep), [47802] skipped
    // (NPC talking with a selectable Sim), [47803] queued behind player orders, [47804] errors, [47805] automatic calls seen.
    // Check: MealCallGroupCheck (below).
    public static partial class Fixes
    {
        const int kMcgWould = 47800, kMcgAsleep = 47801, kMcgSocial = 47802, kMcgBehind = 47803, kMcgErrors = 47804, kMcgCalls = 47805;

        static void ApplyMealCallGroup()
        {
            if (!ShortcutOn("mealcallgroup")) return;  // swaps CallToMeal.Run only when on at load
            Patch(typeof(ServingContainerGroup.CallToMeal), "Run", typeof(McgHook), "RunHook", "RunOrig");
        }

        // Pure (also used by the check): what happens to one listed Sim. 0 = EA's AddNext, 1 = not called (asleep),
        // 2 = not called (NPC talking with a selectable Sim), 3 = queued behind the player's orders. A selectable cook = 0.
        internal static int McgRule(bool cookSelectable, bool asleep, bool npcTalksWithPlayer, bool hasPlayerOrder)
        {
            if (cookSelectable) return 0;
            return asleep ? 1 : npcTalksWithPlayer ? 2 : hasPlayerOrder ? 3 : 0;
        }

        // A player order in the Sim's queue: a non-autonomous entry of a selectable Sim (an NPC takes no player orders).
        static bool McgHasPlayerOrder(Sim s)
        {
            if (!s.IsSelectable || s.InteractionQueue == null) return false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i != null && !i.Autonomous) return true;
            return false;
        }

        internal static int McgFor(bool cookSelectable, Sim s)
        {
            if (cookSelectable) return 0;
            bool npc = !IsPlayerSim(s);
            return McgRule(false, s.IsSleeping, npc && McbSocialWithPlayer(s), McgHasPlayerOrder(s));
        }

        static void McgBefore(ServingContainerGroup.CallToMeal ia)
        {
            if (ia == null) return;
            ServingContainerGroup.CallToMeal.Definition d = ia.InteractionDefinition as ServingContainerGroup.CallToMeal.Definition;
            Sim cook = ia.Actor;
            ServingContainerGroup dish = ia.Target;
            if (d == null || d.SelectedSims == null || cook == null || dish == null || cook.IsSelectable) return;
            int[] c = PatchCounters();
            c[kMcgCalls]++;
            bool on = ShortcutOn("mealcallgroup");
            List<Sim> keep = null, behind = null;
            for (int i = 0; i < d.SelectedSims.Count; i++)
            {
                Sim s = d.SelectedSims[i];
                int why = s == null || s.HasBeenDestroyed ? 0 : McgFor(false, s);
                if (why == 0) { if (keep != null) keep.Add(s); continue; }
                if (!on) { c[kMcgWould]++; if (keep != null) keep.Add(s); continue; }
                if (keep == null) keep = new List<Sim>(d.SelectedSims.GetRange(0, i));
                if (why == 3) { if (behind == null) behind = new List<Sim>(); behind.Add(s); }
                c[why == 1 ? kMcgAsleep : why == 2 ? kMcgSocial : kMcgBehind]++;
            }
            if (keep == null) return;  // nobody taken out: EA's list as it is
            d.SelectedSims = keep;
            if (behind == null) return;
            foreach (Sim s in behind)
            {
                // EA's own GrabAServing, priority and flags (CallToMeal.Run), queued at the end instead of next
                InteractionInstance e = ServingContainerGroup.ServingContainerGroup_GrabAServing.Singleton.CreateInstance(dish, s,
                    new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                s.InteractionQueue.Add(e);
            }
        }

        public class McgHook
        {
            public bool RunHook()
            {
                try { McgBefore((object)this as ServingContainerGroup.CallToMeal); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMcgErrors]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; } // receives ServingContainerGroup+CallToMeal.Run's original body
        }

        // MealCallGroupCheck run: the rule rows. result: one line "mealcallgroup result (switch on|off): would 47800=, asleep
        //   47801=, social 47802=, behind 47803=, errors 47804=, calls 47805=" (also to ts3native.log for the queue's logRequire).
        public static object MealCallGroupCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("mealcallgroup");
            string counters = "would 47800=" + c[kMcgWould] + ", asleep 47801=" + c[kMcgAsleep] + ", social 47802=" + c[kMcgSocial]
                + ", behind 47803=" + c[kMcgBehind] + ", errors 47804=" + c[kMcgErrors] + ", calls 47805=" + c[kMcgCalls];
            if (what == "result")
            {
                string line = "mealcallgroup result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "mealcallgroup <run|result>";
            bool rows = McgRule(true, true, true, true) == 0 && McgRule(false, false, false, false) == 0 && McgRule(false, true, true, true) == 1
                && McgRule(false, false, true, true) == 2 && McgRule(false, false, false, true) == 3;
            return "mealcallgroup check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counters;
        }
    }
}
