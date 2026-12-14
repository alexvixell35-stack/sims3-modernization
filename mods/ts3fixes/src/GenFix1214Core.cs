namespace Ts3Fixes
{
    // Game-independent rules of GenFix1214.cs (docs/2053). Self-check: tools/selftest/genfix1214.
    public static class GenFix1214Core
    {
        // bodyhairmom: EA's `!flag3 || num < dad + mom` is always true once the mom branch ran (num < mom), so dad always
        // overwrote mom's body hair. Dad's copy runs only when the call before it (mom's) copied nothing.
        public static bool SkipSecondBodyHair(bool firstCallCopied) { return firstCallCopied; }

        // plantcloneoutcome: CloneOutcome is Bad = 0, Good = 1, Perfect = 2 (the caller rolls GetInt(2): 0 or 1). EA reads
        // Perfect -> Good, Good -> Evil, Bad -> Normal traits; the fix reads Good -> Normal, Bad -> Evil: swap the two lists.
        public static bool SwapPlantLists(int outcome) { return outcome == 0 || outcome == 1; }

        // magicairoccult: EA's PetPregnancy rolls RandomChance01(mChanceOfRandomOccultMutation); 0 (the default) never hits.
        public static bool MutationPossible(float chance) { return chance > 0f; }
    }
}
