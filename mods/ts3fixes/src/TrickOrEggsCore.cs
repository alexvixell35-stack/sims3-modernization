namespace Ts3Fixes
{
    // Game-independent rule of trickoreggs (TrickOrEggs.cs, docs/2585). Self-check: tools/selftest/trickoreggs.
    public static class TrickOrEggsCore
    {
        // EA's age test (Autonomy.CheckAvailability): every bit of the Sim's age/species flags must be in the tuning's set.
        public static bool AgeAllowed(uint simFlags, uint tuningFlags)
        {
            return (simFlags & tuningFlags) == simFlags;
        }

        // Run EA's Init (egg roll included), or skip the egg roll and go straight to EA's other vandalism branch?
        // The egg throw's tuning refuses the vandal's age, so EA's forced egg interaction would fail its insert Test.
        // mutant: ["teens lose the egg roll","return on && vandalThere && tuningKnown && !eggAgeOk;","return on && vandalThere;"]
        public static bool SkipEggRoll(bool on, bool vandalThere, bool tuningKnown, bool eggAgeOk)
        {
            return on && vandalThere && tuningKnown && !eggAgeOk;
        }
    }
}
