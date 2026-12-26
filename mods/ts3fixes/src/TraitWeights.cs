using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // traitweights (tuning kTraitWeights, default off; docs/2092). EA bug [verified, decompiled]: Genetics.SelectGeneticTrait
    // draws a baby's inherited trait from the grandparents' or the parents' traits. For each draw it builds the weight list
    // with AddWeights(list, positive) then AddWeights(list, negative), and reads the drawn index the other way round:
    // index < negative.Count is the negative trait at index, else the positive trait at index - negative.Count. So each trait
    // is drawn with another trait's RandomWeight. The same method's "random traits" draw builds negative first and reads it
    // the same way, which is the intended order. With EA's tuned weights (positive traits mostly 15-20, negative 2-10) an
    // average-mood baby takes a negative parent or grandparent trait about 29% of the time instead of about 13% (docs/2092 §1).
    // Fix: inside SelectGeneticTrait, when foundNeg was false at entry (the branch that mixes both lists), the first AddWeights of
    // a draw over a grandparent or parent pair adds the negative weights, then the positive ones; the pair's second call is
    // skipped. EA's draw, read and lists are untouched. Every baby (EA bug fix).
    // Counters [9977] draws reordered, [9978] would reorder (switch off), [9979] errors, [9980] spare.
    public static partial class Fixes
    {
        // The running SelectGeneticTrait's pair lists (null outside it). Saved and restored around a nested call.
        static List<Trait> sTwtGpPos, sTwtGpNeg, sTwtPPos, sTwtPNeg, sTwtSkip;
        static bool sTwtIn, sTwtFoundNeg;

        static void ApplyTraitWeights()
        {
            Patch(typeof(Genetics), "SelectGeneticTrait", new Type[] { typeof(Random), typeof(float), typeof(List<Genetics.InheritedTraitSource>), typeof(bool).MakeByRefType(),
                typeof(SimDescription), typeof(List<Trait>), typeof(List<Trait>), typeof(List<Trait>), typeof(List<Trait>), typeof(List<Trait>), typeof(List<Trait>), typeof(List<TraitNames>) },
                typeof(TwHook), "SelectHook", "SelectOrig");
            Patch(typeof(Genetics), "AddWeights", new Type[] { typeof(List<float>), typeof(List<Trait>) }, typeof(TwHook), "AddHook", "AddOrig");
        }

        // Agent check (repro traitweights-check): hooks in place, switch and counters. The live case is any average-mood birth
        // whose parents or grandparents have both positive and negative traits (docs/2092 §3).
        public static string TraitWeightsCheck(string what)
        {
            int[] c = PatchCounters();
            return "traitweights " + what + ": hooks=" + EpSwapCount(typeof(TwHook)) + "/2 switch=" + (ShortcutOn("traitweights") ? 1 : 0)
                + " reordered=" + c[9977] + " would=" + c[9978] + " errors=" + c[9979];
        }

        public class TwHook
        {
            public static bool SelectHook(Random rnd, float traitSource, List<Genetics.InheritedTraitSource> traitSources, ref bool foundNeg, SimDescription babySim,
                List<Trait> gpPos, List<Trait> gpNeg, List<Trait> pPos, List<Trait> pNeg, List<Trait> remaining, List<Trait> negative, List<TraitNames> babyTraitNames)
            {
                List<Trait> a = sTwtGpPos, b = sTwtGpNeg, c = sTwtPPos, d = sTwtPNeg, e = sTwtSkip;
                bool wasIn = sTwtIn, wasFound = sTwtFoundNeg;
                sTwtGpPos = gpPos; sTwtGpNeg = gpNeg; sTwtPPos = pPos; sTwtPNeg = pNeg; sTwtSkip = null;
                sTwtIn = true; sTwtFoundNeg = foundNeg;
                try
                {
                    return SelectOrig(rnd, traitSource, traitSources, ref foundNeg, babySim, gpPos, gpNeg, pPos, pNeg, remaining, negative, babyTraitNames);
                }
                finally
                {
                    sTwtGpPos = a; sTwtGpNeg = b; sTwtPPos = c; sTwtPNeg = d; sTwtSkip = e; sTwtIn = wasIn; sTwtFoundNeg = wasFound;
                }
            }
            public static bool SelectOrig(Random rnd, float traitSource, List<Genetics.InheritedTraitSource> traitSources, ref bool foundNeg, SimDescription babySim,
                List<Trait> gpPos, List<Trait> gpNeg, List<Trait> pPos, List<Trait> pNeg, List<Trait> remaining, List<Trait> negative, List<TraitNames> babyTraitNames) { return false; } // receives Genetics.SelectGeneticTrait

            public static void AddHook(List<float> weights, List<Trait> traits)
            {
                int v = TraitWeightsCore.kEa;
                List<Trait> neg = null;
                try
                {
                    bool pairPos = traits != null && (traits == sTwtGpPos || traits == sTwtPPos);
                    neg = traits == sTwtGpPos ? sTwtGpNeg : sTwtPNeg;
                    bool skip = sTwtSkip != null && traits == sTwtSkip;
                    v = TraitWeightsCore.Decide(ShortcutOn("traitweights"), sTwtIn, sTwtFoundNeg, skip, pairPos, weights != null && weights.Count == 0);
                    if (v == TraitWeightsCore.kWould && traits.Count > 0 && neg != null && neg.Count > 0) PatchCounters()[9978]++;
                }
                catch (Exception) { PatchCounters()[9979]++; v = TraitWeightsCore.kEa; }
                if (v == TraitWeightsCore.kSkip) { sTwtSkip = null; return; }
                if (v == TraitWeightsCore.kReorder && neg != null)
                {
                    AddOrig(weights, neg);
                    AddOrig(weights, traits);
                    sTwtSkip = neg;
                    if (traits.Count > 0 && neg.Count > 0) PatchCounters()[9977]++;
                    return;
                }
                AddOrig(weights, traits);
            }
            public static void AddOrig(List<float> weights, List<Trait> traits) { } // receives Genetics.AddWeights
        }
    }
}
