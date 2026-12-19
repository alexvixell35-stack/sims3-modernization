namespace Ts3Fixes
{
    // Pure decision of buffanimstale / buffanimstalehh (BuffAnimStale.cs, docs/2113). No game types: the selftest
    // (tools/selftest/buffanimstale) compiles it alone.
    public static class BuffAnimStaleCore
    {
        public const int kLeave = 0, kDrop = 1, kHhLeft = 2;

        // Install the hook only when one of the switches is on at load.
        public static bool Install(bool on, bool onHh) { return on || onHh; }

        // listed: the buff is one whose animation callbacks build state that its OnRemoval tears down (SoCold, Haunted,
        // TooSpicy). current: the queued instance is still the one the Sim's BuffManager holds for that buff.
        // hasCallbacks: the interaction carries a pre or post callback.
        public static int Decide(bool on, bool onHh, bool household, bool listed, bool current, bool hasCallbacks)
        {
            if (!listed || current || !hasCallbacks) return kLeave;
            if (household) return onHh ? kDrop : (on ? kHhLeft : kLeave);
            return on ? kDrop : kLeave;
        }
    }
}
