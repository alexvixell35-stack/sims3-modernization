namespace Ts3Fixes
{
    // Game-independent rule of impressdecayonce (CelFix1214.cs, docs/2054). Self-check: tools/selftest/celfix1214.
    public static class CelFix1214Core
    {
        // elapsed = hours since the attempt, applied = hours-since-attempt the decay was last charged up to (below min or
        // negative: none yet), min / rate = EA's kMinimumTimeToDecayImpressCelebrityPoints / ...LostPerSimHour.
        // EA charges (elapsed - min) * rate on every call; the fix charges only the part not charged yet. Truncated to
        // whole points like EA's (uint) cast.
        public static uint Owed(float elapsed, float applied, float min, float rate)
        {
            if (elapsed < min) return 0u;
            float from = applied > min ? applied : min;
            if (elapsed <= from) return 0u;
            float p = (elapsed - from) * rate;
            return p < 1f ? 0u : (uint)p;
        }
    }
}
