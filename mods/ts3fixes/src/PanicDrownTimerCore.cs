namespace Ts3Fixes
{
    // Game-independent rule of panicdrowntimer (PanicDrownTimer.cs, docs/2747). Self-check: tools/selftest/panicdrowntimer.
    // `life` is the drown loop's lifetime, `resetAt` the lifetime at EA's last "the lifeguard is rescuing" reset
    // (0 = never reset), `timeout` EA's kDrownTimeout.
    public static class PanicDrownTimerCore
    {
        // The lifetime EA's check should see: counted from the last reset.
        public static float Effective(float life, float resetAt)
        {
            float e = life - resetAt;
            return e < 0f ? 0f : e;
        }

        // EA's reset point: past the timeout (counted from the last reset) with the lifeguard in Rescue.
        public static bool ResetsNow(float life, float resetAt, float timeout, bool rescuing)
        {
            return rescuing && Effective(life, resetAt) >= timeout;
        }

        // EA as shipped gives up here although the reset timer has not run out: the reset went into a copy of LoopData.
        public static bool GivesUpEarly(float life, float resetAt, float timeout, bool rescuing)
        {
            return !rescuing && life >= timeout && Effective(life, resetAt) < timeout;
        }
    }
}
