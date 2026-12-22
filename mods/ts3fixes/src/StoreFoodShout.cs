using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // storefoodshout (tuning kStoreFoodShout, ON by default, restores EA intent; docs/2112 section "Store food shouts").
    //
    // [verified, decompiled Sims3.Store.Objects.IceCreamMaker.IceCreamMadeCallback, ChocolateFountain.ChangeChocolate.Run]
    // When the store ice cream maker finishes a batch, and when a Sim refills the store chocolate fountain, EA "shouts":
    // every actor of the lot (Lot.GetAllActors, so pets too) whose Hunger is below the shout tuning gets a High priority
    // GetIceCream / HaveSome pushed with InteractionQueue.AddNext. The only test on the way is the dish's own Test
    // (charred, servings, flavor, human, autonomous vampire), so service Sims, ungreeted walk-bys, townies on a community lot
    // and Sims of other households drop what they do (AddNext also drops their lower priority queue) and take the servings.
    // EA's own group-food rule (ServingContainerGroup.CallToMeal's lists, the rule storecalltomeal also uses) only calls
    // humans of the cook's household, or Sims with a household who are greeted on a residential lot and are not a service
    // Sim, never a non-playable ghost or a Sim the cook cannot socialise with.
    // Fix: the two dish Tests answer false for a shout push to a Sim outside that rule, so InsertInteraction never adds it
    // (its own failure path). A push is a shout push only while the shout runs: the ice cream callback is bracketed by a
    // swap of IceCreamMadeCallback (a scope keyed by the running task), the fountain shout is the refilling Sim's own task
    // while its current interaction is ChangeChocolate on this fountain. The cook's own pushes, every other caller of the
    // two Tests (pie menu, autonomy, the queued instance when it starts) and the shout's hunger test are EA's.
    //
    // Counters: [29600] would (a shout push the rule leaves out, runtime switch off: EA's push kept), [29601] shout pushes
    // refused, [29602] shout pushes kept (inside the rule), [29603] errors. Check: StoreFoodShoutCheck (CallToMealStoreChecks.cs).
    public static partial class Fixes
    {
        const int kSfsWould = 29600, kSfsFixed = 29601, kSfsKept = 29602, kSfsErrors = 29603;

        const BindingFlags kSfsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        static readonly Type sSfsIceDef = SfsNested(typeof(IceCreamMaker), "GetIceCream", "Definition");
        static readonly Type sSfsFountainDef = SfsNested(typeof(ChocolateFountain), "HaveSome", "Definition");
        static readonly Type sSfsChange = SfsNested(typeof(ChocolateFountain), "ChangeChocolate", null);
        static readonly FieldInfo sSfsIceCook = typeof(IceCreamMaker).GetField("mCurrentSim", kSfsAll);

        static Type SfsNested(Type owner, string name, string inner)
        {
            Type t = owner.GetNestedType(name, BindingFlags.Public | BindingFlags.NonPublic);
            return t == null || inner == null ? t : t.GetNestedType(inner, BindingFlags.Public | BindingFlags.NonPublic);
        }

        // A running shout: the task it runs on, the dish and the cook.
        sealed class SfsScope { public ObjectGuid Task; public object Dish; public Sim Cook; public Lot Lot; }
        static readonly List<SfsScope> sSfsScopes = new List<SfsScope>();

        static void ApplyStoreFoodShout()
        {
            if (!ShortcutOn("storefoodshout")) return;
            if (sSfsIceDef == null || sSfsFountainDef == null || sSfsChange == null || sSfsIceCook == null)
            {
                AppliedLog().Add("storefoodshout: not found: IceCreamMaker.GetIceCream.Definition / ChocolateFountain.HaveSome.Definition / ChangeChocolate / IceCreamMaker.mCurrentSim");
                return;
            }
            Patch(typeof(IceCreamMaker), "IceCreamMadeCallback", Type.EmptyTypes, typeof(SfsIceCbHook), "CbHook", "CbOrig");
            Patch(sSfsIceDef, "Test", null, typeof(SfsIceTestHook), "TestHook", "TestOrig");
            Patch(sSfsFountainDef, "Test", null, typeof(SfsFountainTestHook), "TestHook", "TestOrig");
        }

        // Pure (also used by the check): EA's CallToMeal rule for one Sim. sameHousehold = the Sim's household is the cook's.
        internal static bool SfsEaRule(bool human, bool ghostOk, bool canSocialise, bool sameHousehold, bool hasHousehold, bool residential, bool greeted, bool service)
        {
            if (!human || !ghostOk || !canSocialise) return false;
            if (sameHousehold) return true;
            return hasHousehold && residential && greeted && !service;
        }

        // EA's rule (ServingContainerGroup.CallToMeal's lists) for sim, called by cook to a dish on lot.
        internal static bool SfsEaRule(Sim cook, Sim sim, Lot lot)
        {
            if (cook == null || sim == null || lot == null || sim.SimDescription == null) return false;
            return SfsEaRule(sim.SimDescription.IsHuman, !sim.SimDescription.IsGhost || sim.SimDescription.IsPlayableGhost,
                OccultImaginaryFriend.CanSimSocializeWithSim(cook, sim), sim.Household == cook.Household, sim.Household != null,
                lot.IsResidentialLot, sim.IsGreetedOnLot(lot), sim.Service != null);
        }

        // The shout this Test runs in, or null when it is not a shout push.
        static SfsScope SfsShout(GameObject dish)
        {
            ObjectGuid task = Simulator.CurrentTask;
            for (int i = sSfsScopes.Count - 1; i >= 0; i--)
                if (sSfsScopes[i].Task == task && sSfsScopes[i].Dish == dish) return sSfsScopes[i];
            if (!(dish is ChocolateFountain)) return null;
            IScriptProxy tp = Simulator.GetProxy(task);
            Sim cook = tp != null ? tp.Target as Sim : null;
            if (cook == null || cook.HasBeenDestroyed) return null;
            InteractionInstance cur = cook.CurrentInteraction;
            if (cur == null || cur.GetType() != sSfsChange || cur.Target != dish) return null;
            SfsScope s = new SfsScope();
            s.Task = task; s.Dish = dish; s.Cook = cook; s.Lot = dish.LotCurrent;
            return s;
        }

        // False when the push must be refused (switch on, a shout push outside EA's rule).
        static bool SfsAllow(Sim a, GameObject dish)
        {
            try
            {
                if (a == null || dish == null) return true;
                SfsScope shout = SfsShout(dish);
                if (shout == null || shout.Cook == a) return true;
                int[] c = PatchCounters();
                if (SfsEaRule(shout.Cook, a, shout.Lot)) { c[kSfsKept]++; return true; }
                if (!ShortcutOn("storefoodshout")) { c[kSfsWould]++; return true; } // switch flipped off after load: EA's push kept
                c[kSfsFixed]++;
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSfsErrors]++; return true; }
        }

        static SfsScope SfsEnter(object dish, Sim cook, Lot lot)
        {
            SfsScope s = new SfsScope();
            s.Task = Simulator.CurrentTask; s.Dish = dish; s.Cook = cook; s.Lot = lot;
            sSfsScopes.Add(s);
            return s;
        }

        // Harness probe (repro storefoodshout-force): the dish's Test for sim, run as if inside cook's shout on dish.
        // The lot is the cook's (the dish may be a bare instance that is in no world). Returns the Test's answer; the counters
        // move as for a real shout push. EA's Test may throw on a bare dish (only reached when the push is let through).
        delegate bool SfsIceTestFn(Sim a, IceCreamMaker target, bool isAutonomous, ref GreyedOutTooltipCallback cb);
        delegate bool SfsFountainTestFn(Sim a, ChocolateFountain target, bool isAutonomous, ref GreyedOutTooltipCallback cb);
        public static bool StoreFoodShoutProbe(object dish, Sim cook, Sim sim)
        {
            if (!(dish is GameObject)) throw new ArgumentException("storefoodshout probe: no dish");
            Type def = dish is IceCreamMaker ? sSfsIceDef : dish is ChocolateFountain ? sSfsFountainDef : null;
            if (def == null) throw new ArgumentException("storefoodshout probe: dish is not an IceCreamMaker or ChocolateFountain");
            object single = def.DeclaringType.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
            MethodInfo test = def.GetMethod("Test", kSfsAll);
            SfsScope s = SfsEnter(dish, cook, cook != null ? cook.LotCurrent : null);
            try
            {
                // bind-ok: the hooked EA Test; MethodInfo.Invoke on a swapped body throws TargetException
                GreyedOutTooltipCallback cb = null;
                if (dish is IceCreamMaker) return ((SfsIceTestFn)Delegate.CreateDelegate(typeof(SfsIceTestFn), single, test))(sim, (IceCreamMaker)dish, false, ref cb);
                return ((SfsFountainTestFn)Delegate.CreateDelegate(typeof(SfsFountainTestFn), single, test))(sim, (ChocolateFountain)dish, false, ref cb);
            }
            finally { sSfsScopes.Remove(s); }
        }

        public class SfsIceCbHook
        {
            public void CbHook()
            {
                SfsScope s = null;
                try
                {
                    IceCreamMaker m = (object)this as IceCreamMaker;
                    Sim cook = m != null ? sSfsIceCook.GetValue(m) as Sim : null;
                    if (cook != null) s = SfsEnter(m, cook, m.LotCurrent);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSfsErrors]++; }
                try { CbOrig(); }
                finally { if (s != null) sSfsScopes.Remove(s); }
            }
            public void CbOrig() { } // receives IceCreamMaker.IceCreamMadeCallback's original body
        }

        public class SfsIceTestHook
        {
            public bool TestHook(Sim a, IceCreamMaker target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!SfsAllow(a, target)) return false;
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
            }
            public bool TestOrig(Sim a, IceCreamMaker target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives IceCreamMaker.GetIceCream.Definition.Test
        }

        public class SfsFountainTestHook
        {
            public bool TestHook(Sim a, ChocolateFountain target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!SfsAllow(a, target)) return false;
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
            }
            public bool TestOrig(Sim a, ChocolateFountain target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives ChocolateFountain.HaveSome.Definition.Test
        }
    }
}
