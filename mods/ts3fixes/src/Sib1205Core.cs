namespace Ts3Fixes
{
    // portalbeamgone, waterjumpgone, watchfirefail and their household gate sibstalehh (Sib1205.cs, docs/982): the
    // game-independent rules, checked offline by tools/selftest/sib1205.
    public static class Sib1205Core
    {
        // Does the fix act for this Sim? Off: never. On: every Sim the household gate allows (NPCs always; household and
        // selected Sims only with sibstalehh).
        public static bool Acts(bool on, bool hhOn, bool playerSim) { return on && (hhOn || !playerSim); }

        // watchfirefail: take the Sim off the fire's watcher list when its WatchFire.Run ended without watching: Run
        // returned false (a route failed or was cancelled; EA's own daredevil return already removes it) or threw (a reset).
        // A Run that returned true watched (or panicked at home, where EA removes it itself): left as EA has it.
        public static bool WfRemove(bool acts, bool returned, bool result) { return acts && (!returned || !result); }
    }
}
