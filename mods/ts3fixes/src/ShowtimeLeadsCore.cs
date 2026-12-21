namespace Ts3Fixes
{
    // Game-independent rules of ShowtimeLeads.cs (docs/2365). Self-check: tools/selftest/showtimeleads.
    public static class ShowtimeLeadsCore
    {
        // stagelightstuck: Sleep(1) ticks a StartSequence waits for another sequence on the same light before it takes the
        // light anyway. A real sequence runs two RequestState calls (a few seconds of animation).
        public const int kLightWaitCap = 900;

        // At entry: is the light's mTransitioning flag stale? True when it is set but no StartSequence of this session is
        // running on the light (saved true, or left true by a Sim reset that ran no finally).
        public static bool LightFlagStale(bool on, bool flag, int owners) { return on && flag && owners <= 0; }

        // While waiting: give up the wait and take the light.
        public static bool LightWaitOver(bool on, int waited) { return on && waited > kLightWaitCap; }

        // After EA's StartSequence: clear the flag it left set because it did not return (ResetException or a throw).
        public static bool LightClearAfter(bool on, bool returned, bool flag) { return on && !returned && flag; }

        // magicvolunteerwait: Sleep(0) frames the magician waits for the volunteer's queue to empty.
        public const int kVolunteerWaitCap = 600;

        // One frame of the wait. 0 = queue empty, go on with EA's run; 1 = volunteer gone; 2 = magician cancelled;
        // 3 = cap reached; 4 = wait another frame.
        public static int VolunteerStep(bool gone, bool empty, bool actorCancelled, int frames)
        {
            if (gone) return 1;
            if (empty) return 0;
            if (actorCancelled) return 2;
            if (frames >= kVolunteerWaitCap) return 3;
            return 4;
        }

        // stagefootprintfail: after a failed route to the setup spot, turn the stage's discouragement footprint back on
        // (EA turned it off just before the route) when the route was SetupStage's and no show or SimFest owns the stage.
        // 0 = leave it, 1 = restore, 2 = would restore (switch off).
        public static int FootprintAfterRoute(bool on, bool routed, bool fromSetup, bool showInProgress, bool simFest)
        {
            if (routed || !fromSetup || showInProgress || simFest) return 0;
            return on ? 1 : 2;
        }
    }
}
