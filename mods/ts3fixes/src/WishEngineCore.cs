namespace Ts3Fixes
{
    // Game-independent rules of the wish engine fixes (WishEngine.cs, docs/924). Offline self-check:
    // tools/selftest/wishengine (node tools/selftest/wishengine/run.ts).
    public static class WishEngineCore
    {
        // wishweightscalehh (docs/924 §5.1): ActiveDreamNode.CalculateWeight returns 1 for a node whose six weights are all 0
        // and that has no gate, but for one with a gate (a zero-check flag, a required or excluded trait) the same base 1 goes
        // through the gates and is divided by 100 with the rest: 0.01. A gate should only exclude. With the switch on, a node
        // whose weights are all 0 and that passed its gates gets 1, as the plain path. An exclusion (-1, or 0) and every node
        // with a weight stay EA's.
        public static float Weight(bool on, float weightSum, float eaWeight)
        {
            return on && weightSum == 0f && eaWeight > 0f ? 1f : eaWeight;
        }

        // The case the switch changes: zero weights, passed the gates, EA's gated answer (below the plain path's 1).
        public static bool GatedZeroWeight(float weightSum, float eaWeight)
        {
            return weightSum == 0f && eaWeight > 0f && eaWeight < 1f;
        }
    }
}
