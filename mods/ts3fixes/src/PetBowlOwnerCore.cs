namespace Ts3Fixes
{
    // Game-independent decisions of petbowlowner (PetBowlOwner.cs, docs/2119), kept free of game types so the offline
    // self-test (tools/selftest/petbowlowner) compiles it alone.
    public static class PboCore
    {
        public const int Ea = 0, Refuse = 1, Release = 2, Would = 3;

        // PetBowl.SetOwner(newOwner). eaTakes: EA's own gate passes (a pet, not a deer or raccoon, not the owner already),
        // so EA would make newOwner the owner and subscribe its household. resident: newOwner's household lives on the
        // bowl's lot (EA's HouseholdSimsChanged handler drops an owner whose household does not; BedSingle.ClaimOwnership
        // asks the same). hasOwner: the bowl has an owner now, whose household handler EA never removes on a change.
        // household: the bowl's lot is the active household's home, or the new or old owner is a player Sim.
        public static int Decide(bool on, bool onHh, bool household, bool eaTakes, bool resident, bool hasOwner)
        {
            if (!eaTakes) return Ea;
            if (resident && !hasOwner) return Ea;
            bool act = on && (!household || onHh);
            if (!act) return Would;
            return resident ? Release : Refuse;
        }
    }
}
