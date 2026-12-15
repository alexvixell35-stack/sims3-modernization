namespace Ts3Fixes
{
    // Game-independent rules of PetFix1215.cs (docs/2066). Self-check: tools/selftest/petfix1215.
    public static class PetFix1215Core
    {
        // dogdigweight: DogHuntingSkill builds the rock / gem / metal WeightedHuntingData with (min weight, max weight) = (MaxWeight, MaxWeight),
        // so the skill interpolation between the two never happens. The fragment sibling passes (MinWeight, MaxWeight).
        // Returns the min weight to pass.
        public static int MinWeightArg(bool on, int minWeight, int maxWeight)
        {
            return on ? minWeight : maxWeight;
        }
    }
}
