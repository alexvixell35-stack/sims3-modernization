namespace Ts3Fixes
{
    // Game-independent rules of BoobyTrapSnitch.cs (docs/2149). Self-check: tools/selftest/boobytrapsnitch.
    public static class BoobyTrapSnitchCore
    {
        // A callback from a broadcaster that is no longer Punishment's current set-trap broadcaster (ended earlier in the same
        // pass, or replaced) is skipped: EA's own end of the broadcast means "caught once".
        public static bool SkipStale(bool isCurrent)
        {
            return !isCurrent;
        }

        // After EA's body: the prankster was caught (EA set CanceledByScript on the owner) and the broadcaster is still the
        // current one, so it is ended the way the banned-object sibling ends its own.
        public static bool EndAfter(bool caught, bool stillCurrent)
        {
            return caught && stillCurrent;
        }
    }
}
