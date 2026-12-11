namespace Ts3Fixes
{
    // Game-independent rules of dancejigfail / dancejigfailhh (DanceJig.cs, docs/385 §2). Self-check: tools/selftest/dancejigfail.
    // EA's dancing-jig walk (Stereo.DanceSolo / DanceFloorStore / Sim.RobotDance) answers a failed plan itself, before
    // DoRoute: `!route.PlanToPoint(p).Succeeded() || !actor.DoRoute(route)`. With the switch on, a failed plan of a Sim in
    // scope goes to DoRoute as every other failed walk does.
    public static class DanceJigCore
    {
        public const int kWalk = 0, kHandOver = 1, kEaSilent = 2, kWould = 3, kExempt = 4;

        // planned: the jig plan succeeded; scope: HhSharedCore.Scope (human, household with hh, base switch first).
        public static int Decide(bool planned, int scope)
        {
            if (planned) return kWalk;
            if (scope == HhSharedCore.kGo) return kHandOver;
            if (scope == HhSharedCore.kWould) return kWould;
            if (scope == HhSharedCore.kExempt) return kExempt;
            return kEaSilent;
        }

        public static int Scope(bool human, bool player, bool on, bool hhOn) { return HhSharedCore.Scope(true, human, player, on, on && hhOn); }
    }
}
