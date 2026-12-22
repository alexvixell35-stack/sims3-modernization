using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // storecalltomeal (tuning kStoreCallToMeal, ON by default, restores EA intent; docs/2112).
    //
    // [verified, decompiled TeppanyakiGrill, WoodFireOven, DeepFryerVegas, ServingContainerGroup] The three store cooking
    // objects end a group meal by pushing ServingContainerGroup.CallToMeal with their own list: Lot.GetAllActors() (every
    // human and pet on the lot) and an empty menu text. The grill and the oven take the cook out of the list; the fryer
    // does not. CallToMeal.Run then queues a player-priority Grab A Serving on every listed Sim and one more on the cook.
    // EA's own lists (CallToMeal's menu entries and GetCallToMealInteractionForEveryone) only take humans who are in the
    // cook's household, or greeted on a residential lot and not a service Sim, and never a non-playable ghost. So the
    // store meal pulls the maid, the mail carrier, ungreeted walk-bys and every Sim on a community lot off what they do,
    // and the fryer cook queues two servings.
    // Fix: before EA's Run, a CallToMeal whose definition has the empty menu text of the store callers (EA's own entries
    // all carry a text; the only other caller with an empty one is the wedding cake cut, which is left alone) keeps only
    // the Sims EA's GetCallToMealInteractionForEveryone lists for this cook and dish. Nobody is added, EA's Run does the
    // rest. Applies to every cook: the list of who is called is not a route, teleport, fake or save change.
    //
    // Counters: [27400] would (a store call with Sims EA's list leaves out, runtime switch off: EA's list kept),
    // [27401] store calls trimmed, [27402] Sims taken out of those calls, [27403] errors. Check: CallToMealStoreChecks.cs.
    public static partial class Fixes
    {
        const int kSctmWould = 27400, kSctmFixed = 27401, kSctmDropped = 27402, kSctmErrors = 27403;

        static void ApplyStoreCallToMeal()
        {
            if (!ShortcutOn("storecalltomeal")) return;
            Patch(typeof(ServingContainerGroup.CallToMeal), "Run", typeof(SctmHook), "RunHook", "RunOrig");
        }

        // Pure (also used by the check): the Sims of the store list that EA's own list also holds, in the store list's order.
        internal static List<T> SctmKeep<T>(List<T> store, List<T> ea, out int dropped) where T : class
        {
            List<T> keep = new List<T>();
            dropped = 0;
            foreach (T s in store)
            {
                if (s != null && ea.Contains(s) && !keep.Contains(s)) keep.Add(s);
                else dropped++;
            }
            return keep;
        }

        // Pure: is this the store callers' definition? An empty (not null) menu text on a dish that is not the wedding cake.
        internal static bool SctmStoreCall(string menuText, bool weddingCake)
        {
            return menuText != null && menuText.Length == 0 && !weddingCake;
        }

        static void SctmBefore(ServingContainerGroup.CallToMeal ia)
        {
            if (ia == null) return;
            ServingContainerGroup.CallToMeal.Definition d = ia.InteractionDefinition as ServingContainerGroup.CallToMeal.Definition;
            Sim a = ia.Actor;
            ServingContainerGroup t = ia.Target;
            if (d == null || d.SelectedSims == null || a == null || t == null || t.LotCurrent == null) return;
            if (!SctmStoreCall(d.MenuText, t is WeddingCake)) return;
            InteractionObjectPair iop = ServingContainerGroup.CallToMeal.GetCallToMealInteractionForEveryone(a, t);
            ServingContainerGroup.CallToMeal.Definition ea = iop == null ? null : iop.InteractionDefinition as ServingContainerGroup.CallToMeal.Definition;
            if (ea == null || ea.SelectedSims == null) return;
            int dropped;
            List<Sim> keep = SctmKeep(d.SelectedSims, ea.SelectedSims, out dropped);
            if (dropped == 0) return;
            int[] c = PatchCounters();
            if (!ShortcutOn("storecalltomeal")) { c[kSctmWould]++; return; } // switch flipped off after load: the store list is kept
            d.SelectedSims = keep;
            c[kSctmFixed]++;
            c[kSctmDropped] += dropped;
        }

        public class SctmHook
        {
            public bool RunHook()
            {
                try { SctmBefore((object)this as ServingContainerGroup.CallToMeal); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSctmErrors]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; } // receives ServingContainerGroup+CallToMeal.Run's original body
        }
    }
}
