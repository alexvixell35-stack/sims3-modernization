namespace Ts3Fixes
{
    // Game-independent rule of MournReact.cs (docs/2173). Self-check: tools/selftest/mournreact.
    public static class MournReactCore
    {
        // EA's UrnstoneHeartBrokenReaction means to skip a Sim whose current interaction is Mourn, but compares the
        // interaction instance with Mourn's definition (never equal). The skip compares the instance's definition.
        public static bool Skip(bool on, bool currentIsMourn)
        {
            return on && currentIsMourn;
        }

        // EA's own test, kept as the mutant: an instance is never its definition, so it never skips.
        public static bool EaSkip(object currentInstance, object mournDefinition)
        {
            return currentInstance != null && currentInstance == mournDefinition;
        }
    }
}
