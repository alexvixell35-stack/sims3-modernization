using System;
using Ts3Fixes;

static class PortalAskTest
{
    static int fails;
    static void Check(bool got, bool want, string what) { if (got != want) { fails++; Console.WriteLine("FAIL " + what + ": got " + got); } }

    static int Main()
    {
        const int S = PortalAskCore.kSpiral, B = PortalAskCore.kBookcase, N = PortalAskCore.kNone;
        // spiral: refused whatever the rooms (EA's IsAllowedThrough ignores them)
        Check(PortalAskCore.Refused(S, true, 3, 4, -1, -1), true, "spiral toddler refused");
        Check(PortalAskCore.Refused(S, false, 3, 4, -1, -1), false, "spiral adult allowed");
        // bookcase: only front room -> back room, both known and different
        Check(PortalAskCore.Refused(B, true, 2, 7, 2, 7), true, "bookcase front->back refused");
        Check(PortalAskCore.Refused(B, true, 7, 2, 2, 7), false, "bookcase back->front never locked (a Sim behind it can leave)");
        Check(PortalAskCore.Refused(B, true, 2, 7, -1, 7), false, "bookcase unknown front room");
        Check(PortalAskCore.Refused(B, true, 2, 2, 2, 2), false, "bookcase same room both sides");
        Check(PortalAskCore.Refused(B, true, -1, 7, -1, 7), false, "bookcase unknown front room, unknown from room");
        Check(PortalAskCore.Refused(B, true, 2, -1, 2, -1), false, "bookcase unknown back room, unknown to room");
        Check(PortalAskCore.Refused(B, true, 5, 7, 2, 7), false, "bookcase from a third room into the back room");
        Check(PortalAskCore.Refused(B, true, 2, 5, 2, 7), false, "bookcase from the front room to a third room");
        Check(PortalAskCore.Refused(B, false, 2, 7, 2, 7), false, "bookcase can open");
        Check(PortalAskCore.Refused(N, true, 2, 7, 2, 7), false, "other portal owner");
        // lock decision
        Check(PortalAskCore.ExemptFor(true, true, false), true, "worker: the plain player check, household Sim exempt");
        Check(PortalAskCore.ExemptFor(true, false, true), false, "worker: never the HouseholdExempt value (it must not run there)");
        Check(PortalAskCore.ExemptFor(false, false, true), true, "sim thread: HouseholdExempt");
        Check(PortalAskCore.ExemptFor(false, true, false), false, "sim thread: not the worker value");
        Check(PortalAskCore.Lock(true, false, false, true, false), true, "NPC, switch on");
        Check(PortalAskCore.Lock(true, false, false, false, false), false, "switch off: count only");
        Check(PortalAskCore.Lock(true, false, true, true, false), false, "household, hh off");
        Check(PortalAskCore.Lock(true, false, true, true, true), true, "household, hh on");
        Check(PortalAskCore.Lock(true, true, false, true, true), false, "already locked: unchanged");
        Check(PortalAskCore.Lock(false, false, false, true, true), false, "not refused: never locked");
        Console.WriteLine(fails == 0 ? "portalask selftest: all passed" : "portalask selftest: " + fails + " failed");
        return fails == 0 ? 0 : 1;
    }
}
