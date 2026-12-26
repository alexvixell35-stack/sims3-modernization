namespace Ts3Fixes
{
    // Game-independent rules of GhostHunterFix1215.cs (docs/2069). Self-check: tools/selftest/ghhfix1215.
    public static class GhostHunterFix1215Core
    {
        // GhostHunterJob.SetupTasks (GhostlyPresence) raises the static ScanForGhosts.NumberOfInstances and adds the terrain interaction
        // before base.SetupTasks, which returns false when no task could be made; ShutDown only lowers the count for a set-up job.
        // Returns the count that must stand after SetupTasks: one lower when this call raised it and the setup failed.
        // removeScan: that lowering reached 0, so the terrain interaction goes too.
        public static int CountAfterSetup(bool on, bool setupOk, int before, int now, out bool removeScan)
        {
            removeScan = false;
            if (!on || setupOk || before < 0 || now != before + 1) return now;
            removeScan = before == 0;
            return before;
        }
    }
}
