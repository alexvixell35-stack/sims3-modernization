// Usage: node tools/selftest/rworld/run.ts  (compiles this with mods/ts3fixes/src/RworldCore.cs)
// Offline self-check of RworldCore.cs (docs/984): landmemo freshness, scope and table size; vehpick hide rule; limoleak, mailroute, lockvisit rules.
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
        Check(RworldCore.LimoDrop(false, false, false), "out of world, no driver, not reserved: destroyed");
        Check(!RworldCore.LimoDrop(true, false, false), "placed in the world: kept");
        Check(!RworldCore.LimoDrop(false, true, false), "has a driver: kept");
        Check(!RworldCore.LimoDrop(false, false, true), "the Sim's reserved vehicle: kept");
        Check(RworldCore.MailDrop(false, true, false), "doRoute false, failed or unplanned: dropped");
        Check(!RworldCore.MailDrop(false, true, true), "planned: kept");
        Check(!RworldCore.MailDrop(true, true, false), "doRoute true (EA already routed): kept");
        Check(!RworldCore.MailDrop(false, false, false), "no route: nothing to drop");
        Check(RworldCore.LockScope(true, false, false, false), "autonomous NPC trip: in scope");
        Check(!RworldCore.LockScope(false, false, false, true), "player order (not autonomous): never");
        Check(!RworldCore.LockScope(true, true, false, true), "user-directed priority: never");
        Check(!RworldCore.LockScope(true, false, true, false) && RworldCore.LockScope(true, false, true, true), "household only with the hh switch");
        Check(RworldCore.LockAll(3, 3, false), "every door locked: yes");
        Check(!RworldCore.LockAll(3, 2, false), "one door open: no");
        Check(!RworldCore.LockAll(0, 0, false), "no doors: no");
        Check(!RworldCore.LockAll(3, 3, true), "already on the lot: no");
        Check(RworldCore.LockRefuse(150f, 100f, 120f, true), "recorded 50 min ago, still locked: refused");
        Check(!RworldCore.LockRefuse(150f, 100f, 120f, false), "a door was unlocked: not refused");
        Check(!RworldCore.LockRefuse(230f, 100f, 120f, true), "older than the ttl: not refused");
        Check(!RworldCore.LockRefuse(50f, 100f, 120f, true), "clock went back: not refused");
        Console.WriteLine(sFails == 0 ? "rworld selftest: ok" : "rworld selftest: " + sFails + " failed");
        return sFails == 0 ? 0 : 1;
    }
}
