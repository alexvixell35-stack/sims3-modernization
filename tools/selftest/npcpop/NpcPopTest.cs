using System;
using Ts3Fixes;

// Offline checks of NpcPopCore (doorbumpdedup, sendhomenull, npcpopcensus; docs/997).
static class NpcPopTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // Bump(on, changed)
        Check(NpcPopCore.Bump(true, true) == NpcPopCore.kBump, "changed: bump, switch on");
        Check(NpcPopCore.Bump(false, true) == NpcPopCore.kBump, "changed: bump, switch off");
        Check(NpcPopCore.Bump(true, false) == NpcPopCore.kSkip, "no change, on: skip");
        Check(NpcPopCore.Bump(false, false) == NpcPopCore.kWould, "no change, off: would skip (still bumps)");
        // GreetChanged(lotsBefore, simsBefore, lotsAfter, simsAfter)
        Check(!NpcPopCore.GreetChanged(3, 2, 3, 2), "greet again, same Sim, lot already greeted: no change");
        Check(NpcPopCore.GreetChanged(3, -1, 4, 1), "first greet on the lot: changed");
        Check(NpcPopCore.GreetChanged(3, 1, 3, 2), "another member greeted on a greeted lot: changed");
        Check(NpcPopCore.GreetChanged(4, 1, 3, -1), "ungreet removes lot and list: changed");
        Check(!NpcPopCore.GreetChanged(2, -1, 2, -1), "ungreet of a lot never greeted: no change");
        Check(NpcPopCore.GreetChanged(2, 1, 2, -1), "ungreet removes the last Sim only: changed");
        Check(NpcPopCore.GreetChanged(3, 1, 4, 1), "greeted-lot count moved, per-Sim list equal: changed");
        // SendHome(on, inScope, hasHome, created)
        Check(NpcPopCore.SendHome(true, true, true, false) == NpcPopCore.kSendGuard, "home, no Sim, NPC: guarded");
        Check(NpcPopCore.SendHome(true, false, true, false) == NpcPopCore.kSendExempt, "household without sendhomenullhh: EA's");
        Check(NpcPopCore.SendHome(false, true, true, false) == NpcPopCore.kSendEa, "switch off: EA's");
        Check(NpcPopCore.SendHome(true, true, false, false) == NpcPopCore.kSendEa, "no home lot: EA's (its own checks)");
        Check(NpcPopCore.SendHome(true, true, true, true) == NpcPopCore.kSendEa, "Sim exists: EA's go-home");
        // ShortRole(created, removed)
        Check(NpcPopCore.ShortRole(100f, 150f), "removed 50 min after made: short");
        Check(!NpcPopCore.ShortRole(100f, 220f), "removed 120 min after: not short");
        Check(!NpcPopCore.ShortRole(-1f, 50f), "made before the census: unknown, not short");
        Check(!NpcPopCore.ShortRole(100f, 90f), "clock went back (load): not short");
        // Reinstantiated(last, now)
        Check(NpcPopCore.Reinstantiated(1000f, 1100f), "again after 100 min: churn");
        Check(!NpcPopCore.Reinstantiated(1000f, 1180f), "again after 180 min: not counted");
        Check(!NpcPopCore.Reinstantiated(1000f, 900f), "clock went back (new world): not counted");
        Check(!NpcPopCore.Reinstantiated(-1f, 10f), "first seen: not counted");
        // FireBuffChanged(lotHasFire, otherSimOnFire)
        Check(NpcPopCore.FireBuffChanged(false, false), "only this Sim could set the lot on fire: changed");
        Check(!NpcPopCore.FireBuffChanged(true, false), "lot has a fire: answer stays true");
        Check(!NpcPopCore.FireBuffChanged(false, true), "another Sim on the lot burns: answer stays true");
        // OccultChanged(known, before, after)
        Check(!NpcPopCore.OccultChanged(true, 4u, 4u), "already that occult: no change");
        Check(NpcPopCore.OccultChanged(true, 0u, 4u), "occult added: changed");
        Check(NpcPopCore.OccultChanged(false, 4u, 4u), "mask unreadable: bump");
        // InstNullGuard(on, nullSeen)
        Check(NpcPopCore.InstNullGuard(true, true) == NpcPopCore.kGuardSwallow, "null instantiate in the call, on: ends cleanly");
        Check(NpcPopCore.InstNullGuard(false, true) == NpcPopCore.kGuardWould, "off: EA's exception, counted");
        Check(NpcPopCore.InstNullGuard(true, false) == NpcPopCore.kGuardRethrow, "other NRE: passed on");
        // ServicesLoopSleep(throws)
        Check(NpcPopCore.ServicesLoopSleep(1) == 1, "first throw: 1 sim-min");
        Check(NpcPopCore.ServicesLoopSleep(NpcPopCore.kServicesLoopMax) == 1, "at the cap: still resumes");
        Check(NpcPopCore.ServicesLoopSleep(NpcPopCore.kServicesLoopMax + 1) == -1, "past the cap: gives up (EA's end)");
        // RobotNullRoot(preMade, before, after)
        Check(NpcPopCore.RobotNullRoot(false, 12, 12), "new NPC, household unchanged: null description, answer null");
        Check(NpcPopCore.RobotNullRoot(false, -1, -1), "no NPC household: null description, answer null");
        Check(!NpcPopCore.RobotNullRoot(false, 12, 13), "a Sim was made before the NRE: passed on");
        Check(!NpcPopCore.RobotNullRoot(true, 12, 12), "pre-made Sim update: passed on");
        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
