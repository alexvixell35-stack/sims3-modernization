using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rules of the trait fixes (TraitScan.cs, docs/2027). Self-check: tools/selftest/traitscan.
    public static class TraitScanCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // ---- 1. traitinheritweight ----
        // EA's decode in Genetics.SelectGeneticTrait: an index below negCount is the negative list, the rest is the
        // positive list shifted by negCount.
        public static bool DecodeNeg(int index, int negCount) { return index < negCount; }

        // The chance that the decode lands in the negative list, for a weight list built negatives first (the fix and
        // EA's random branch) or positives first (EA's grandparent and parent branches).
        public static float NegChance(float[] pos, float[] neg, bool negFirst)
        {
            List<float> w = new List<float>();
            if (negFirst) { w.AddRange(neg); w.AddRange(pos); }
            else { w.AddRange(pos); w.AddRange(neg); }
            float total = 0f, hit = 0f;
            for (int i = 0; i < w.Count; i++)
            {
                total += w[i];
                if (DecodeNeg(i, neg.Length)) hit += w[i];
            }
            return total > 0f ? hit / total : 0f;
        }

        // ---- 2. traitrandomweight ----
        // Median of the positive weights (0 when there is none).
        public static float Median(List<float> weights)
        {
            List<float> w = new List<float>();
            for (int i = 0; i < weights.Count; i++) if (weights[i] > 0f) w.Add(weights[i]);
            if (w.Count == 0) return 0f;
            w.Sort();
            int mid = w.Count / 2;
            return w.Count % 2 == 1 ? w[mid] : (w[mid - 1] + w[mid]) / 2f;
        }

        // A listed trait whose weight is EA's 0 is rolled with the median; any other weight is left alone.
        public static float RollWeight(bool listed, float weight, float median)
        {
            return listed && weight == 0f && median > 0f ? median : weight;
        }

        // ---- 3. lovestoswimscuba ----
        // EA adds (multiplier - 1) to the scuba gain modifier with the trait. It is taken back only while the modifier
        // still holds at least that much, so a modifier that never got it (or lost it already) is not pushed past 0.
        public static bool SwimRemove(float current, float amount)
        {
            const float eps = 0.0001f;
            if (amount == 0f || float.IsNaN(amount) || float.IsNaN(current)) return false;
            return amount > 0f ? current >= amount - eps : current <= amount + eps;
        }

        // ---- 4. traitrollconflicts ----
        // Guids of TraitNames (checked against the game enum when the fix applies).
        public const ulong kGood = 13271263770231522080uL, kMeanSpirited = 344525470744996544uL;
        public const ulong kGeniusPet = 7744221293964774864uL, kCluelessPet = 7744221293964774816uL;
        public const ulong kLoyalPet = 7744222393476402496uL, kIndependentPet = 329888918886769712uL;
        public const ulong kFriendlyPet = 7744221293964774848uL, kShyPet = 7744221293964774960uL;
        public const ulong kLovesTheCold = 16570432197585053056uL, kLovesTheHeat = 16570432197585053057uL;

        // Pairs that contradict each other but share no conflict set in the trait XML.
        public static readonly ulong[] kPairs = { kGood, kMeanSpirited, kGeniusPet, kCluelessPet, kLoyalPet, kIndependentPet, kFriendlyPet, kShyPet, kLovesTheCold, kLovesTheHeat };

        public static bool Contradict(ulong a, ulong b)
        {
            for (int i = 0; i + 1 < kPairs.Length; i += 2)
                if ((a == kPairs[i] && b == kPairs[i + 1]) || (a == kPairs[i + 1] && b == kPairs[i])) return true;
            return false;
        }

        // ---- 5. couchpotatojog ----
        // EA's Couch Potato test of AthleticGameObject.WorkOut.
        public static bool CouchPotatoBlocks(bool couchPotato, float mood, float minMood) { return couchPotato && mood < minMood; }

        // ---- 6. hydrophobicpetpuddle ----
        // EA's autonomous NeatPet gate of both PlayInPuddle tests, for HydrophobicPet.
        public static bool PuddleBlocks(bool autonomous, bool hydrophobicPet) { return autonomous && hydrophobicPet; }
    }
}
