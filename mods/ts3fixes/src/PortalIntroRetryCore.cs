namespace Ts3Fixes
{
    // Game-independent rule of PortalIntroRetry.cs (docs/2141). Self-check: tools/selftest/portalintroretry.
    public static class PortalIntroRetryCore
    {
        // TimePortal.TrySpawnTimePortal reaches its "no home lot: return" exit (no retry armed, an out-of-world portal left
        // behind) exactly when no portal is on the active home lot, the intro may run, and there is no active home lot.
        public static bool Retry(bool on, bool portalExists, bool canRunIntro, bool hasActiveHomeLot)
        {
            return on && !portalExists && canRunIntro && !hasActiveHomeLot;
        }
    }
}
