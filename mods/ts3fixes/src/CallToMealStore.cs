using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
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
    // all carry a text; the only other caller with an empty one is the wedding cake cut, handled by weddingcakecall below) keeps only
    // the Sims EA's GetCallToMealInteractionForEveryone lists for this cook and dish. Nobody is added, EA's Run does the
    // rest. Applies to every cook: the list of who is called is not a route, teleport, fake or save change.
    //
    // weddingcakecall (tuning kWeddingCakeCall, ON by default, restores EA intent; docs/2112 section "Wedding cake"):
    // [verified, decompiled WeddingCake's partner join Run] the cake cut builds its CallToMeal from Lot.GetSims() (every human
    // on the lot but the couple and video takers) with an empty menu text, so the caterer, bartender, maid, paparazzi and
    // ungreeted walk-bys queue a player-priority Grab A Serving. With this switch the same hook keeps, of the cake's list,
    // the Sims EA's GetCallToMealInteractionForEveryone lists for the cutter, plus the host and guests of a party on the
    // cake's lot (EA's Party.GetIsGuestOrHostAtAParty, its Host and Guests), so a wedding on a community lot keeps its
    // guests. The hook goes in when storecalltomeal or weddingcakecall is on at load.
    // Counters [29604] would (runtime switch off), [29605] cake calls trimmed, [29606] Sims taken out, [29607] errors.
    //
    // Counters: [27400] would (a store call with Sims EA's list leaves out, runtime switch off: EA's list kept),
    // [27401] store calls trimmed, [27402] Sims taken out of those calls, [27403] errors. Check: CallToMealStoreChecks.cs.
    public static partial class Fixes
    {
        const int kSctmWould = 27400, kSctmFixed = 27401, kSctmDropped = 27402, kSctmErrors = 27403;
        const int kWccWould = 29604, kWccFixed = 29605, kWccDropped = 29606, kWccErrors = 29607;

        static void ApplyStoreCallToMeal()
        {
            if (!ShortcutOn("storecalltomeal") && !ShortcutOn("weddingcakecall")) return;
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

        // Pure (also used by the check): the Sims of the cake's list that EA's list or the party holds, in the cake list's order.
        internal static List<T> WccKeep<T>(List<T> cake, List<T> ea, List<T> party, out int dropped) where T : class
        {
            List<T> both = new List<T>(ea);
            foreach (T s in party) if (!both.Contains(s)) both.Add(s);
            return SctmKeep(cake, both, out dropped);
        }

        // The host and guests of a party held on lot, among sims (EA's own party lookup per Sim).
        static List<Sim> WccPartySims(List<Sim> sims, Lot lot)
        {
            List<Sim> r = new List<Sim>();
            foreach (Sim s in sims)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                Party p = Party.GetIsGuestOrHostAtAParty(s);
                if (p != null && p.Lot == lot && (p.Host == s || (p.Guests != null && p.Guests.Contains(s)))) r.Add(s);
            }
            return r;
        }

        static void WccBefore(ServingContainerGroup.CallToMeal.Definition d, Sim a, WeddingCake cake)
        {
            try
            {
                InteractionObjectPair iop = ServingContainerGroup.CallToMeal.GetCallToMealInteractionForEveryone(a, cake);
                ServingContainerGroup.CallToMeal.Definition ea = iop == null ? null : iop.InteractionDefinition as ServingContainerGroup.CallToMeal.Definition;
                if (ea == null || ea.SelectedSims == null) return;
                int dropped;
                List<Sim> keep = WccKeep(d.SelectedSims, ea.SelectedSims, WccPartySims(d.SelectedSims, cake.LotCurrent), out dropped);
                if (dropped == 0) return;
                int[] c = PatchCounters();
                if (!ShortcutOn("weddingcakecall")) { c[kWccWould]++; return; } // switch off: the cake's list is kept
                d.SelectedSims = keep;
                c[kWccFixed]++;
                c[kWccDropped] += dropped;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWccErrors]++; }
        }

        static void SctmBefore(ServingContainerGroup.CallToMeal ia)
        {
            if (ia == null) return;
            ServingContainerGroup.CallToMeal.Definition d = ia.InteractionDefinition as ServingContainerGroup.CallToMeal.Definition;
            Sim a = ia.Actor;
            ServingContainerGroup t = ia.Target;
            if (d == null || d.SelectedSims == null || a == null || t == null || t.LotCurrent == null) return;
            if (t is WeddingCake && d.MenuText != null && d.MenuText.Length == 0) { WccBefore(d, a, (WeddingCake)t); return; }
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
