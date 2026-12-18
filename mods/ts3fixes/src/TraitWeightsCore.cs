namespace Ts3Fixes
{
    // Game-independent rule of traitweights (TraitWeights.cs, docs/2092). Self-check: tools/selftest/traitweights.
    public static class TraitWeightsCore
    {
        // What one Genetics.AddWeights call does inside SelectGeneticTrait. 0 = EA's call, 1 = add the pair's negative weights,
        // then its positive ones (the order EA reads the index in), 2 = skip (the negative list was already added by 1),
        // 3 = would reorder (switch off, EA's call).
        public const int kEa = 0, kReorder = 1, kSkip = 2, kWould = 3;
        // mutant: ["reorders outside SelectGeneticTrait","!inSelect) return kEa","false) return kEa"]
        // mutant: ["reorders the positive-only branch","|| foundNegAtEntry) return kEa","|| false) return kEa"]
        // mutant: ["skip lost","pendingSkip) return on ? kSkip","false) return on ? kSkip"]
        // mutant: ["reorders a non-empty list","!weightsEmpty) return kEa","false) return kEa"]
        // mutant: ["off reorders","!on) return kWould","false) return kWould"]
        // inSelect: SelectGeneticTrait runs; foundNegAtEntry: its foundNeg was true at entry (then EA builds the positive list
        // alone and reads it as such: correct); pendingSkip: this call is the negative list of a pair already reordered;
        // pairPositive: this call adds a grandparent or parent positive list; weightsEmpty: the weight list is still empty
        // (EA's first AddWeights of a draw).
        public static int Decide(bool on, bool inSelect, bool foundNegAtEntry, bool pendingSkip, bool pairPositive, bool weightsEmpty)
        {
            if (!inSelect || foundNegAtEntry) return kEa;
            if (pendingSkip) return on ? kSkip : kEa;
            if (!pairPositive) return kEa;
            if (!weightsEmpty) return kEa;
            if (!on) return kWould;
            return kReorder;
        }

        // EA's read of a draw over a pair: index < negCount -> negative list, else positive list at index - negCount.
        // Returns the weight the drawn trait was given: with EA's build order (positive first) it is the weight at that slot of
        // [pos..., neg...]; with the fixed order, the trait's own weight. Used by the self-check.
        public static float WeightGiven(float[] pos, float[] neg, int index, bool fixedOrder)
        {
            float[] built = new float[pos.Length + neg.Length];
            if (fixedOrder) { neg.CopyTo(built, 0); pos.CopyTo(built, neg.Length); }
            else { pos.CopyTo(built, 0); neg.CopyTo(built, pos.Length); }
            return built[index];
        }
    }
}
