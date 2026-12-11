namespace Ts3Fixes
{
    // Game-independent rules of taxiwarm, servicewarm and shorememo (docs/910). Offline self-check: tools/selftest/smooth2.
    public static class SmoothCore
    {
        // taxiwarm: drivers to take out of the pool at once so that `want` free descriptions end up on top (0 = nothing to do).
        // The first `free` CreateNpcDriver calls reuse the pooled ones, the rest are built; all go back afterwards.
        public static int TaxiTake(int free, int want)
        {
            if (want > 8) want = 8;
            if (want <= 0 || free >= want) return 0;
            return want;
        }

        // taxiwarm: descriptions that were built, given drivers made and free ones on top before
        public static int TaxiBuilt(int made, int free) { return made > free ? made - free : 0; }

        // servicewarm: more builds one service gets, given its pool, its tuning and the load's remaining budget
        public static int ServiceWant(int pool, int max, int budget)
        {
            if (pool < 0 || max <= pool || budget <= 0) return 0;
            return max - pool < budget ? max - pool : budget;
        }

        // shorememo: a kept answer is served while its age is within the ttl (ticks); a clock that went back is stale
        public static bool ShoreFresh(long now, long at, long ttl) { return now >= at && now - at <= ttl; }
    }
}
