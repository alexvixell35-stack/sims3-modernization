namespace Ts3Fixes
{
    // alarmteardown2, alarmteardown2hh and disposebase3 (AlarmSib1205.cs, docs/907): the game-independent rules, checked
    // offline by tools/selftest/alarmsib1205.
    public static class AlarmSib1205Core
    {
        // Does the fix act for this Sim? Off: never. On: NPCs always; household and selected Sims only with the hh gate.
        public static bool Acts(bool on, bool hhOn, bool playerSim) { return on && (hhOn || !playerSim); }

        // Is the interaction's stored alarm still pending when the interaction ends? A valid handle with time left: EA's
        // callback would still run later on the ended interaction. An invalid handle, or one that fired already (no time
        // left: the manager no longer knows it), needs nothing.
        public static bool Stray(bool handleValid, float minutesLeft) { return handleValid && minutesLeft > 0f; }

        // beehivealarm: EA held a handle and its code cleared or replaced it (its own remove looked in the wrong manager):
        // the old handle is removed again where it lives. No old handle, or the field unchanged: nothing.
        public static bool Rearmed(bool hadOld, bool changed) { return hadOld && changed; }
    }
}
