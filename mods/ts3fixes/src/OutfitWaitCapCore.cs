namespace Ts3Fixes
{
    // Game-independent decisions of outfitwaitcap (OutfitWaitCap.cs, docs/2088), kept free of game types so the offline
    // self-test (tools/selftest/outfitwaitcap) compiles it alone.
    public static class OwcCore
    {
        public const int Wait = 0, Cut = 1, Would = 2;
        // The cap: both clocks must pass it. Sim minutes alone would cut a slow outfit build at the highest game speed; real
        // time alone would cut it while the game was paused or slowed. An outfit build that works takes real seconds.
        public const float CapSimMinutes = 60f;
        public const int CapRealMs = 30000;

        // One call of an outfit wait's loop function. ready: EA's own loop function just ended the wait (StageComplete).
        // simMinutes: the loop's lifetime (LoopData.mLifeTime); realMs: real time since this hook first saw the wait;
        // counted: the switch-off case was already counted for this wait.
        public static int Decide(bool on, bool ready, float simMinutes, int realMs, bool counted)
        {
            if (ready) return Wait;
            if (simMinutes < CapSimMinutes || realMs < CapRealMs) return Wait;
            if (on) return Cut;
            return counted ? Wait : Would;
        }
    }
}
