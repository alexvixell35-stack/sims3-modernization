using System;
using Ts3Fixes;

static class BoxStallWaitTest
{
    static int fails;
    static void Check(int got, int want, string what) { if (got != want) { fails++; Console.WriteLine("FAIL " + what + ": got " + got); } }

    static int Main()
    {
        const int W = BoxStallWaitCore.kWait, C = BoxStallWaitCore.kEndCap, G = BoxStallWaitCore.kEndGone, H = BoxStallWaitCore.kLeftHousehold;
        Check(BoxStallWaitCore.Decide(30f, true, false, false, false, 10f), W, "both switches off: vanilla, even past the cap or horse gone");
        Check(BoxStallWaitCore.Decide(-1f, false, false, true, false, 10f), W, "horse's Enter / Exit not queued yet: no clock");
        Check(BoxStallWaitCore.Decide(9.9f, false, false, true, false, 10f), W, "under the cap");
        Check(BoxStallWaitCore.Decide(10f, false, false, true, false, 10f), C, "NPC at the cap");
        Check(BoxStallWaitCore.Decide(10f, false, true, true, false, 10f), H, "household at the cap, hh off: left waiting");
        Check(BoxStallWaitCore.Decide(10f, false, true, true, true, 10f), C, "household at the cap, hh on");
        Check(BoxStallWaitCore.Decide(10f, false, false, false, true, 10f), C, "hh alone covers NPCs");
        Check(BoxStallWaitCore.Decide(1f, true, true, true, false, 10f), G, "horse gone: crash guard for every scope");
        Check(BoxStallWaitCore.Decide(-1f, true, false, true, false, 10f), G, "horse gone before the clock");
        Console.WriteLine(fails == 0 ? "boxstallwait selftest: all passed" : "boxstallwait selftest: " + fails + " failed");
        return fails == 0 ? 0 : 1;
    }
}
