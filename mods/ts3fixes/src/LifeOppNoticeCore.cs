namespace Ts3Fixes
{
    // Game-independent rule of lifeoppnotice (LifeOppNotice.cs, docs/2085). Self-check: tools/selftest/lifeoppnotice.
    public static class LifeOppNoticeCore
    {
        // What the hook does after EA's counter update ran. 0 = nothing (no skill to test), 1 = call EA's own
        // Skill.TestForNewLifetimeOpp (it shows each newly completed challenge once and sends kCompletedSkillAchievement),
        // 2 = would test (switch off, counted only).
        public const int kNone = 0, kTest = 1, kWould = 2;
        // mutant: ["no skill tested","hasSkill) return kNone","false) return kNone"]
        // mutant: ["off tests","!on) return kWould","false) return kWould"]
        // Every Sim: EA's method itself shows the notice only for a selectable Sim, as for the skills that already call it.
        public static int Decide(bool hasSkill, bool on)
        {
            if (!hasSkill) return kNone;
            if (!on) return kWould;
            return kTest;
        }
    }
}
