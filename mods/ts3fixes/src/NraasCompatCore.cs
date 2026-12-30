namespace Ts3Fixes
{
    // Game-independent decisions of the NRaas compat shims (docs/386 L2-L4, NraasCompat.cs). Self-check: tools/selftest/nraascompat.
    // Every shim: off = the mod's own body; household / selected / unknown scope (player true) = the mod's own body.
    public static class NraasCompatCore
    {
        // L3 overwatchshim: skip Overwatch's StuckCheck reset (StuckCheck+ResetTask.Perform) for an NPC our far-Sim T3 park holds
        // (hidden, idle, still by design). Any other Sim, or a Sim we do not hold: the mod's reset.
        public static bool StuckSkip(bool on, bool player, bool parked)
        {
            return on && !player && parked;
        }

        // L2 overwatchshim: the docs/386 G2 refusal (UnloadDesimCore.RecoverRefused) also while the clouding stub is off, so a
        // far-held NPC with no Sim is not rebuilt by Overwatch / ErrorTrap. stubOn: unloaddesim + cloudedborn.
        public static bool RecoverGate(bool stubOn, bool shimOn)
        {
            return stubOn || shimOn;
        }

        // L4 storyprogressionshim: SP's ManagerLot.PassesHomeInspection on a clouded target lot passes, as it does for a lot with
        // no objects at all (HomeInspection.mEmpty). anyPlayer: a mover is household / selected / unknown scope (or the list is
        // null): the mod's own body.
        public static bool InspectPass(bool on, bool lotClouded, bool anyPlayer)
        {
            return on && lotClouded && !anyPlayer;
        }
    }
}
