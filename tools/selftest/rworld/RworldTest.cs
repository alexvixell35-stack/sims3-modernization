// Usage: node tools/selftest/rworld/run.ts  (compiles this with mods/ts3fixes/src/RworldCore.cs)
// Offline self-check of RworldCore.cs (docs/984): landmemo freshness, scope and table size; vehpick hide rule.
using System;
using Ts3Fixes;

static class RworldTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    static int Main()
    {
        Check(RworldCore.LandFresh(100, 40, 60, false, false), "age 60 of ttl 60: fresh");
        Check(!RworldCore.LandFresh(101, 40, 60, false, false), "age 61: stale");
        Check(!RworldCore.LandFresh(10, 40, 60, false, false), "clock went back (new world, rewind): stale");
        Check(!RworldCore.LandFresh(50, 40, 60, true, false) && !RworldCore.LandFresh(50, 40, 60, false, true), "pond freeze state changed: stale");
        Check(RworldCore.LandFresh(50, 40, 60, true, true), "still frozen: fresh");
        Check(RworldCore.LandFresh(40, 40, 0, false, false) && !RworldCore.LandFresh(41, 40, 0, false, false), "ttl 0: only the same tick");
        Check(RworldCore.LandMemoable(true, false, false, false), "live, sim thread, no houseboat: memoable");
        Check(!RworldCore.LandMemoable(false, false, false, false), "build/buy, edit town, CAS: never");
        Check(!RworldCore.LandMemoable(true, true, false, false), "autonomy worker: never");
        Check(!RworldCore.LandMemoable(true, false, true, false) && !RworldCore.LandMemoable(true, false, false, true), "a point on a houseboat lot: never");
        Check(!RworldCore.LandFull(RworldCore.kLandRows - 1) && RworldCore.LandFull(RworldCore.kLandRows), "table full at kLandRows");
        Check(RworldCore.PickHide(false, true, false), "no bikes asked, preferred is a bike: hidden");
        Check(!RworldCore.PickHide(true, true, false), "bikes allowed: EA's answer");
        Check(!RworldCore.PickHide(false, false, false), "preferred is a car: EA's answer");
        Check(!RworldCore.PickHide(false, true, true), "the bike is the current interaction's vehicle: EA's answer");
        Console.WriteLine(sFails == 0 ? "rworld selftest: ok" : "rworld selftest: " + sFails + " failed");
        return sFails == 0 ? 0 : 1;
    }
}
