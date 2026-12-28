// Offline self-check of the nopickwait rules (mods/ts3fixes/src/NoPickWaitCore.cs).
using System;
using Ts3Fixes;

static class NoPickWaitTest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL: " + what); } }

    static int Main()
    {
        for (int n = 1; n < 6; n++) Check(NoPickWaitCore.Minutes(NoPickWaitCore.kHousehold, n) == 5f, "household always 5, n " + n);
        Check(NoPickWaitCore.Minutes(NoPickWaitCore.kSeen, 1) == 5f && NoPickWaitCore.Minutes(NoPickWaitCore.kSeen, 9) == 15f, "seen 5 to 15");
        Check(NoPickWaitCore.Minutes(NoPickWaitCore.kUnseen, 1) == 10f && NoPickWaitCore.Minutes(NoPickWaitCore.kUnseen, 2) == 20f
            && NoPickWaitCore.Minutes(NoPickWaitCore.kUnseen, 9) == 30f, "unseen 10 to 30");
        Check(NoPickWaitCore.Holds(2f, 5f, 9f, true), "waits");
        Check(!NoPickWaitCore.Holds(5f, 5f, 9f, true), "wait over");
        Check(!NoPickWaitCore.Holds(2f, 5f, 1f, true), "did something since");
        Check(!NoPickWaitCore.Holds(2f, 5f, 9f, false), "moved");
        Check(!NoPickWaitCore.Holds(-3f, 5f, 9f, true), "the clock went back (another save)");
        Console.WriteLine(sFail == 0 ? "nopickwait: ok" : "nopickwait: " + sFail + " failed");
        return sFail == 0 ? 0 : 1;
    }
}
