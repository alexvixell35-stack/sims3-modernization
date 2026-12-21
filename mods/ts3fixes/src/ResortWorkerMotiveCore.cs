namespace Ts3Fixes
{
    // Game-independent rule of resortworkermotive (ResortWorkerMotive.cs, docs/2584). Self-check: tools/selftest/resortworkermotive.
    public static class ResortWorkerMotiveCore
    {
        // After EA's ResortWorkerSituation.Working.CleanUp: clear the worker's WorkMotive when it still holds the shift's
        // RolePerformObjectService (EA's CleanUp sets that same value again; every sibling service sets None).
        // mutant: ["another situation's motive cleared","return on && workerThere && stillShiftMotive;","return on && workerThere;"]
        public static bool Clear(bool on, bool workerThere, bool stillShiftMotive)
        {
            return on && workerThere && stillShiftMotive;
        }
    }
}
