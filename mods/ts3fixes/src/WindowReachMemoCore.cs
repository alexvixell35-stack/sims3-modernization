namespace Ts3Fixes
{
    // Game-independent rule of windowreachmemo / windowreachmemohh (WindowReachMemo.cs, docs/714). Self-check:
    // tools/selftest/windowreachmemo.
    public static class WindowReachMemoCore
    {
        public const int kEa = 0, kWould = 1, kSkip = 2;

        // One verdict per Windows.PlanRouteToExtinguish call. memoHit: a fresh entry says this window's spot could not be
        // generated for this router and cone side. spreadProbe: the call comes from Windows.TestCanBeSetOnFire (the
        // spread / setup test that probes with the selected Sim; no Sim acts on its answer); player: the router is a
        // household or selected Sim acting on its own (ExtinguishBase.RemoveFire). on / onHh: the two switches.
        public static int Decide(bool memoHit, bool spreadProbe, bool player, bool on, bool onHh)
        {
            if (!memoHit) return kEa;
            bool sw = spreadProbe ? on : (player ? on && onHh : on);  // windowreachmemohh needs windowreachmemo
            return sw ? kSkip : kWould;
        }

        // Remember a plan only when EA's final (terrain-height) plan found no destination at all: the radial range around
        // the window gave no valid point (geometry), not a path problem of the router.
        public static bool Remember(bool noDestination) { return noDestination; }

        // An entry is fresh for ttlMinutes sim-minutes after it was stored, while the window has not moved; a clock that
        // went back (another world or save loaded) makes it stale. A zero, negative or absurd tuning falls back to 30.
        public static bool Fresh(float nowMin, float storedMin, float ttlMinutes, bool samePlace)
        {
            if (!(ttlMinutes > 0) || ttlMinutes > 1440) ttlMinutes = 30;
            return samePlace && nowMin >= storedMin && nowMin - storedMin < ttlMinutes;
        }
    }
}
