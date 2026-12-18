namespace Ts3Fixes
{
    // Game-independent decisions of horsejumpcb (HorseJumpCb.cs, docs/2089), kept free of game types so the offline
    // self-test (tools/selftest/horsejumpcb) compiles it alone.
    public static class HjcCore
    {
        public const int Ea = 0, Act = 1, Would = 2;

        // HorseJump+RunJumpingCourse.Cleanup. activeRoute: the run still holds its route, so its PostPlanDelegate sits on
        // the static Route.PostPlanCallback; missing: course jumps that no longer exist (EA's Cleanup loop dereferences
        // GetObject<HorseJump> with no null test and throws before it removes the callback and before base.Cleanup).
        public static int Decide(bool on, bool activeRoute, int missing)
        {
            if (!activeRoute && missing <= 0) return Ea;
            return on ? Act : Would;
        }
    }
}
