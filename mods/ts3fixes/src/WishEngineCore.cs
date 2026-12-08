namespace Ts3Fixes
{
    // Game-independent rules of the wish engine fixes (WishEngine.cs, docs/924). Offline self-check:
    // tools/selftest/wishengine (node tools/selftest/wishengine/run.ts).
    public static class WishEngineCore
    {
        // WishTraitShare: a trait tree's root primitive is named "Have <X> Trait", with " (EP<n>)" after it in a pack.
        // shortcut: the same test as WishContentCore.IsTraitRootName (docs/923 §9, PR #1013); keep one when both are merged.
        public static bool IsTraitRootName(string n)
        {
            if (n == null) return false;
            int k = n.LastIndexOf(" (EP");
            if (k > 0 && n.EndsWith(")")) n = n.Substring(0, k);
            return n.Length > "Have  Trait".Length && n.StartsWith("Have ") && n.EndsWith(" Trait");
        }

        // wishweightscalehh (docs/924 §5.1): ActiveDreamNode.CalculateWeight returns 1 for a node whose six weights are all 0
        // and that has no gate, but for one with a gate (a zero-check flag, a required or excluded trait) the same base 1 goes
        // through the gates and is divided by 100 with the rest: 0.01. A gate should only exclude. With the switch on, a node
        // whose weights are all 0 and that passed its gates gets 1, as the plain path. An exclusion (-1, or 0) and every node
        // with a weight stay EA's.
        public static float Weight(bool on, float weightSum, float eaWeight)
        {
            return on && weightSum == 0f && eaWeight > 0f ? 1f : eaWeight;
        }

        // wishtraitgatehh (docs/924 §5.4): DreamNodeInstance.TraitsScore counts only plain trait entries (a required trait the
        // Sim has is not a match), so a node whose list holds only required or excluded entries and whose MinTraitsMatch is
        // above 0 scores 0 for every Sim who passes them: with TraitsZeroCheck the wish is never offered, and its
        // TraitsWeight is never earned. With the switch on, such a node scores 1 for a Sim who passes its gates; EA's -1
        // (a gate failed) and every node with a plain entry stay EA's.
        public static bool GateOnlyZero(float eaScore, int plain, int gates, int minMatch)
        {
            return eaScore == 0f && plain == 0 && gates > 0 && minMatch > 0;
        }

        public static float TraitScore(bool on, float eaScore, int plain, int gates, int minMatch)
        {
            return on && GateOnlyZero(eaScore, plain, gates, minMatch) ? 1f : eaScore;
        }

        // The case the switch changes: zero weights, passed the gates, EA's gated answer (below the plain path's 1).
        public static bool GatedZeroWeight(float weightSum, float eaWeight)
        {
            return weightSum == 0f && eaWeight > 0f && eaWeight < 1f;
        }

        // wishretirehh (docs/924 M2): what happens to a wish that left the offered list (mDreamNodes) during one manager
        // Update. NotLeft: still offered, promised, completed, no longer active, or hidden (not a wish). KeepChain: an
        // unseen completion would still roll children (non-promise-link ones), a chain EA meant. KeepRepeat: EA puts a
        // repeatable wish to sleep and brings it back. Retire: nothing would follow it; its listener goes, and the node stays
        // until EA times it out, still blocking its own tree from offering it again (IsNodeAlreadyActive: node and subject).
        public const int NotLeft = 0, KeepChain = 1, KeepRepeat = 2, Retire = 3;

        public static int LeftPanel(bool visible, bool stillOffered, bool stillActive, bool complete, bool promised,
            int nonPromiseChildren, bool repeatable)
        {
            if (!visible || stillOffered || !stillActive || complete || promised) return NotLeft;
            if (nonPromiseChildren > 0) return KeepChain;
            if (repeatable) return KeepRepeat;
            return Retire;
        }
    }
}
