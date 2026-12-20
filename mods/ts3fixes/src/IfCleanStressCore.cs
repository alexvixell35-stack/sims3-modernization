namespace Ts3Fixes
{
    // Game-independent rule of IfCleanStress.cs (docs/2265). Self-check: tools/selftest/ifcleanstress.
    public static class IfCleanStressCore
    {
        // Does this ImaginaryFriendCleanHouse run check EA's stress exit first? Only a link of the chain Run re-queues
        // itself (EA adds it cancellable by the player); the first run, pushed by the "ask to clean up" social, is not
        // cancellable and runs as EA. The Neat trait's NeatTraitCleanHouse checks its chained runs the same way.
        public static bool CheckStress(bool on, bool chained) { return on && chained; }

        // Outcome codes for the counters: 0 = run as EA, 1 = stopped by the stress exit, 2 = would stop (switch off).
        public static int Outcome(bool on, bool chained, bool stressed)
        {
            if (!chained || !stressed) return 0;
            return CheckStress(on, chained) ? 1 : 2;
        }
    }
}
