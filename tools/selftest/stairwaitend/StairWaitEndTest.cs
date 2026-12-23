using System;
using Ts3Fixes;

// Offline checks of StairWaitEndCore (stairwaitendhh, the household twin of stairwaitend; docs/612 §2).
static class StairWaitEndTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        const int N = StairWaitEndCore.kNone, W = StairWaitEndCore.kWould, P = StairWaitEndCore.kPass;
        Check(StairWaitEndCore.HhPass(true, true, true, true, 5f, 5f) == P, "household asleep 5 sim-min, both on: pass");
        Check(StairWaitEndCore.HhPass(true, true, true, true, 31f, 5f) == P, "household past EA's 30 sim-min: still a pass, never the reset");
        Check(StairWaitEndCore.HhPass(true, false, true, true, 5f, 5f) == W, "twin off: would (vanilla, counted)");
        Check(StairWaitEndCore.HhPass(false, true, true, true, 5f, 5f) == N, "base off: nothing (the twin acts only with stairwaitend)");
        Check(StairWaitEndCore.HhPass(true, true, true, false, 5f, 5f) == N, "NPC: stairwaitend's own 30 sim-min rule, not the twin");
        Check(StairWaitEndCore.HhPass(true, true, false, true, 5f, 5f) == N, "wait already ended: nothing");
        Check(StairWaitEndCore.HhPass(true, true, true, true, 4.9f, 5f) == N, "4.9 of 5 sim-min: not yet");
        Check(StairWaitEndCore.HhPass(true, true, true, true, 1f, 0f) == P, "a 0 tuning counts as 1 sim-min");
        Check(StairWaitEndCore.HhPass(true, true, true, true, 0.5f, -3f) == N, "a negative tuning counts as 1 sim-min (not every tick)");
        Check(StairWaitEndCore.Clamp(5f) == 5f && StairWaitEndCore.Clamp(0.2f) == 1f, "clamp");
        Console.WriteLine("stairwaitend core: " + (sRun - sFail) + "/" + sRun + " ok");
        return sFail == 0 ? 0 : 1;
    }
}
