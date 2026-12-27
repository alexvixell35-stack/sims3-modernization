namespace Ts3Fixes
{
    // Game-independent rule of ShowFix1215.cs (docs/2063). Self-check: tools/selftest/shwfix1215.
    public static class ShowFix1215Core
    {
        // giganorphan: what a gig's job-timeout alarm does. 0 = EA's body, 1 = only EA's own Cleanup (the gig is no job of any
        // career the Sim still has: it was dropped when scheduling failed, or its career is gone).
        public static int Timeout(bool on, bool live)
        {
            return on && !live ? 1 : 0;
        }
    }
}
