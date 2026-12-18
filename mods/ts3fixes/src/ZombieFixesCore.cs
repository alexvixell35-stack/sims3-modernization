namespace Ts3Fixes
{
    // Game-independent decisions of zombieflagsync / zombieflagsynchh / zombiestereoleak (ZombieFixes.cs, docs/2097), kept
    // free of game types so the offline self-test (tools/selftest/zombiefixes) compiles it alone.
    public static class ZfCore
    {
        public const int Ea = 0, Act = 1, Would = 2;

        // A Sim just instantiated (OccultManager.SetupForInstantiatedSim). EA sets SimDescription.IsZombie only in the
        // OnAddition of the Zombie and PermaZombie buffs and clears it only in their OnRemoval; the buffs live on the Sim, so a
        // destroyed Sim drops them without OnRemoval and the flag outlives them. A new Sim has no buff yet unless one waits in
        // TravelBuffs (data has no Travel flag on either zombie buff; checked anyway). player: household, selected or unknown
        // scope, which changes save data only with the hh switch.
        public static int Flag(bool on, bool hhOn, bool isZombie, bool hasZombieBuff, bool zombieBuffWaits, bool player)
        {
            if (!isZombie || hasZombieBuff || zombieBuffWaits) return Ea;
            if (player ? !hhOn : !on) return Would;
            return Act;
        }

        // After Lot.AddZombieDanceStereo: a stereo that did not exist before the call and is not in the world, in an
        // inventory or on a parent is the one EA created and could not place (its else branch only removes it from a world
        // it never entered).
        public static int Stereo(bool on, bool isNew, bool inWorld, bool inInventory, bool hasParent, bool destroyed)
        {
            if (!isNew || inWorld || inInventory || hasParent || destroyed) return Ea;
            return on ? Act : Would;
        }
    }
}
