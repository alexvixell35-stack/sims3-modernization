using System;
using Ts3Fixes;

// Offline self-check of RouteBusyIdleCore (idlebusydefer / carpoolbusydefer, docs/657 §6).
static class RouteBusyIdleTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        Check(RouteBusyIdleCore.IdleDefer(true, false, false, false, 0), "NPC, lock held: skip, EA re-arms");
        Check(!RouteBusyIdleCore.IdleDefer(false, false, false, false, 0), "lock free: EA's body");
        Check(!RouteBusyIdleCore.IdleDefer(true, true, false, false, 0), "household, hh off: EA's body");
        Check(RouteBusyIdleCore.IdleDefer(true, true, true, false, 0), "household, hh on: skip");
        Check(!RouteBusyIdleCore.IdleDefer(true, false, false, true, 0), "queued interaction: EA returns at once anyway");
        Check(RouteBusyIdleCore.IdleDefer(true, false, false, false, RouteBusyIdleCore.kIdleDeferCap - 1), "below the cap: skip");
        Check(!RouteBusyIdleCore.IdleDefer(true, false, false, false, RouteBusyIdleCore.kIdleDeferCap), "at the cap: EA's body");

        Check(RouteBusyIdleCore.CarpoolSleep(true, true, false, false, true, 0), "first check, own task, busy: sleep");
        Check(!RouteBusyIdleCore.CarpoolSleep(false, true, false, false, true, 0), "not the Run's first check: no sleep");
        Check(!RouteBusyIdleCore.CarpoolSleep(true, false, false, false, true, 0), "no safe yield: no sleep");
        Check(!RouteBusyIdleCore.CarpoolSleep(true, true, true, false, true, 0), "household rider, hh off: no sleep");
        Check(RouteBusyIdleCore.CarpoolSleep(true, true, true, true, true, 0), "household rider, hh on: sleep");
        Check(!RouteBusyIdleCore.CarpoolSleep(true, true, false, false, false, 0), "worker not busy: EA's check now");
        Check(!RouteBusyIdleCore.CarpoolSleep(true, true, false, false, true, RouteBusyIdleCore.kCarpoolDeferTicks), "tick cap: EA's check");
        Console.WriteLine(sFails == 0 ? "routebusyidle selftest ok" : "routebusyidle selftest FAILED: " + sFails);
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
