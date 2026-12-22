using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Fixes
{
    // docs/3202: three Kleptomaniac defects. All verified in the decompiled code; nothing measured in game yet.
    //
    // kleptonpcswipe (tuning kKleptoNpcSwipe, ON). SwipeSomethingAutonomous.Definition.Test (the Lot ad the ITUN gives
    //   TraitKleptomaniac 200) has no IsSelectable gate, but the interaction its Run pushes, TraitFunctions.SwipeSomething,
    //   fails its Test for every non-selectable Sim (GenericFail), so InteractionQueue.AddInteraction drops it. An NPC
    //   Kleptomaniac inside the swipe hours, alone in a room on a foreign lot, can pick this ad on every autonomy pass and
    //   nothing happens: the pass is lost and the next one may pick it again. Fix: the autonomous Test refuses
    //   non-selectable Sims (SwipeSomething's own rule), before EA's object query. Counters [32824] would (switch off: a
    //   non-selectable Kleptomaniac reached the test), [32825] refused, [32826] errors.
    // kleptostealpick (tuning kKleptoStealPick, ON, performance beyond EA). TraitKleptomaniacStealItemFromWork / FromSchool
    //   pick a random catalog product and List.Remove it (O(n)) until one passes the price cap, ShowInCatalog and
    //   IsStealable: with a low cap (school, low career levels) and every pack's catalog that is close to n^2/2 compares
    //   once per Kleptomaniac per work or school day end. Fix: the same uniform draw without replacement as a swap-remove
    //   over the list (O(1) per try), the same rule per product, then EA's own AddToInventory. Counters [32827] picks drawn
    //   by the rewrite, [32828] would (switch off), [32829] errors (EA's body runs instead).
    // kleptostealnull (tuning kKleptoStealNull, ON, crash guard). TraitFunctions.AddToInventory sets the object to null when
    //   CreateObjectOutOfWorld throws (its own catch), then calls TryToAdd(null) and null.Destroy(): a NullReferenceException
    //   out of the day-end career or school code. Fix: a wrapper ends that one exception when a product was chosen and the
    //   family inventory exists (EA's other reads), since the object was never made and the rest of EA's body only acts on
    //   a non-null object. Counters [32830] caught, [32831] would (switch off: rethrown). No safe forced trigger (a failing
    //   native create), so the repro drives the same wrapper with a body that throws (KleptoStealCheck "null").
    // Check: KleptoStealChecks.cs.
    public static partial class Fixes
    {
        const int kKnWould = 32824, kKnRefused = 32825, kKnErrors = 32826, kKpDrawn = 32827, kKpWould = 32828, kKpErrors = 32829, kKnlCaught = 32830, kKnlWould = 32831;
        static MethodInfo sKpAdd;

        static void ApplyKleptoSteal()
        {
            if (ShortcutOn("kleptonpcswipe"))
            {
                Type def = typeof(TraitFunctions).Assembly.GetType("Sims3.Gameplay.Core.SwipeSomethingAutonomous+Definition");
                if (def == null) AppliedLog().Add("KleptoSteal: SwipeSomethingAutonomous.Definition not found, kleptonpcswipe not patched");
                else Patch(def, "Test", new Type[] { typeof(Sim), typeof(Lot), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(KsHook), "SwipeTestHook", "SwipeTestOrig");
            }
            if (ShortcutOn("kleptostealpick"))
            {
                sKpAdd = typeof(TraitFunctions).GetMethod("AddToInventory", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, null,
                    new Type[] { typeof(Sim), typeof(BuildBuyProduct), typeof(bool) }, null);
                if (sKpAdd == null) AppliedLog().Add("KleptoSteal: AddToInventory not found, kleptostealpick not patched");
                else
                {
                    Patch(typeof(TraitFunctions), "TraitKleptomaniacStealItemFromWork", new Type[] { typeof(Sim) }, typeof(KsHook), "WorkHook", "WorkOrig");
                    Patch(typeof(TraitFunctions), "TraitKleptomaniacStealItemFromSchool", new Type[] { typeof(Sim) }, typeof(KsHook), "SchoolHook", "SchoolOrig");
                }
            }
            if (ShortcutOn("kleptostealnull"))
                Patch(typeof(TraitFunctions), "AddToInventory", new Type[] { typeof(Sim), typeof(BuildBuyProduct), typeof(bool) }, typeof(KsHook), "AddHook", "AddOrig");
        }

        // The kleptostealnull wrapper: runs body; a NullReferenceException with ours true ends there (switch on) or is rethrown.
        internal delegate void KnlBody();
        internal static void KnlRun(KnlBody body, bool ours)
        {
            try { body(); }
            catch (NullReferenceException)
            {
                if (!ours) throw;
                int[] c = PatchCounters();
                if (!ShortcutOn("kleptostealnull")) { c[kKnlWould]++; throw; }
                c[kKnlCaught]++;
            }
        }

        // Pure: EA's per-product rule for both picks. cap < 0 = no price cap (work, Sim without an occupation).
        internal static bool KpStealable(float price, bool inCatalog, bool stealable, float cap)
        {
            return (cap < 0f || price <= cap) && inCatalog && stealable;
        }

        // Pure: one swap-remove draw. Moves the drawn item to the end of the live part and returns its index there.
        internal static int KpDraw<T>(List<T> l, int live, int r)
        {
            T x = l[r]; l[r] = l[live - 1]; l[live - 1] = x;
            return live - 1;
        }

        // The rewrite: EA's two lists, then uniform draws without replacement until a product passes. Returns false when an
        // error means EA's body should run instead.
        static bool KpPick(Sim actor, bool work)
        {
            int[] c = PatchCounters();
            if (!ShortcutOn("kleptostealpick")) { c[kKpWould]++; return false; }
            try
            {
                List<object> l = work
                    ? UserToolUtils.GetObjectProductListFiltered(4u, 3489660927u, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 0uL, uint.MaxValue, 0u, 0u)
                    : UserToolUtils.GetObjectProductListFiltered(uint.MaxValue, 3489660927u, 1125899906842624uL, ulong.MaxValue, ulong.MaxValue, 0uL, uint.MaxValue, 0u, 0u);
                l.AddRange(UserToolUtils.GetObjectProductListFiltered(128u, 3489660927u, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 0uL, uint.MaxValue, 0u, 0u));
                float cap = work ? (actor.Occupation != null ? actor.Occupation.CareerLevel * TraitTuning.KleptomaniacTraitSimoleonsPerCareerLevel : -1f)
                    : TraitTuning.KleptomaniacTraitMaxValueOfObjectStolenAtSchool;
                BuildBuyProduct pick = null;
                for (int live = l.Count; live > 0 && pick == null; live--)
                {
                    BuildBuyProduct p = l[KpDraw(l, live, RandomUtil.GetInt(live - 1))] as BuildBuyProduct;
                    if (p != null && KpStealable(p.Price, p.ShowInCatalog, p.IsStealable, cap)) pick = p;
                }
                c[kKpDrawn]++;
                sKpAdd.Invoke(null, new object[] { actor, pick, work });
                return true;
            }
            catch (TargetInvocationException e) { throw e.InnerException ?? e; } // EA's AddToInventory threw: its own exception, as in EA's body
            catch (ResetException) { throw; }
            catch (Exception) { c[kKpErrors]++; return false; }
        }

        public class KsHook
        {
            public bool SwipeTestHook(Sim a, Lot target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                try
                {
                    if (a != null && !a.IsSelectable && a.TraitManager != null && a.TraitManager.HasElement(TraitNames.Kleptomaniac))
                    {
                        int[] c = PatchCounters();
                        if (ShortcutOn("kleptonpcswipe")) { c[kKnRefused]++; return false; }
                        c[kKnWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKnErrors]++; }
                return SwipeTestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
            }
            public bool SwipeTestOrig(Sim a, Lot target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives SwipeSomethingAutonomous.Definition.Test's body

            public static void WorkHook(Sim actor) { if (actor == null || !KpPick(actor, true)) WorkOrig(actor); }
            public static void WorkOrig(Sim actor) { } // receives TraitKleptomaniacStealItemFromWork's body
            public static void SchoolHook(Sim actor) { if (actor == null || !KpPick(actor, false)) SchoolOrig(actor); }
            public static void SchoolOrig(Sim actor) { } // receives TraitKleptomaniacStealItemFromSchool's body

            public static void AddHook(Sim actor, BuildBuyProduct productChosen, bool stolenFromWork)
            {
                bool ours = productChosen != null && actor != null && actor.Household != null && actor.Household.SharedFamilyInventory != null;
                KnlRun(delegate { AddOrig(actor, productChosen, stolenFromWork); }, ours);
            }
            public static void AddOrig(Sim actor, BuildBuyProduct productChosen, bool stolenFromWork) { } // receives AddToInventory's body
        }
    }
}
