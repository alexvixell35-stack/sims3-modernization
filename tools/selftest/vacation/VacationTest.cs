using System;
using Ts3Fixes;

// Offline self-check of EaVacationCore (issue #97): every input combination of each decision against its rule written out
// here a second time, plus the named cases from the issue (dead elder, moved-out adult, tick-0 expiry, stuck pickup).
static class VacationTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }
    static bool B(int bits, int i) { return ((bits >> i) & 1) != 0; }

    static void Main()
    {
        for (int m = 0; m < 32; m++)
        {
            bool desc = B(m, 0), sim = B(m, 1), bot = B(m, 2), dead = B(m, 3), same = B(m, 4);
            int v = EaVacationCore.AdultVerdict(desc, sim, bot, dead, same);
            int want = (!desc || sim || bot) ? EaVacationCore.kEaSkips : (dead || !same) ? EaVacationCore.kWeSkip : EaVacationCore.kEaMakes;
            Check(v == want, "verdict " + m);
            Check(EaVacationCore.BringBackAtExit(desc, sim, bot, dead, same) == (want == EaVacationCore.kEaMakes), "exit " + m);
        }
        Check(EaVacationCore.AdultVerdict(true, false, false, true, false) == EaVacationCore.kWeSkip, "dead elder, no household");
        Check(EaVacationCore.AdultVerdict(true, false, false, false, false) == EaVacationCore.kWeSkip, "moved out");
        Check(EaVacationCore.AdultVerdict(true, false, false, false, true) == EaVacationCore.kEaMakes, "normal adult");
        Check(EaVacationCore.AdultVerdict(true, true, false, false, true) == EaVacationCore.kEaSkips, "still has a Sim");

        for (int m = 0; m < 64; m++)
        {
            bool idv = B(m, 0), world = B(m, 1), live = B(m, 2), found = B(m, 3), isSim = B(m, 4), that = B(m, 5);
            bool want = idv && world && live && (!found || (isSim && !that));
            Check(EaVacationCore.RefreshId(idv, world, live, found, isSim, that) == want, "refresh " + m);
        }
        Check(EaVacationCore.RefreshId(true, true, true, false, false, false), "stale id after TryResumeOpportunity");
        Check(!EaVacationCore.RefreshId(true, true, true, true, false, false), "id finds a live object target: kept");

        // vacimportfix defer (docs/2078): DeferVerdict(idValid, sameWorld, curFound, descFound, descDead, simLive, final)
        const int Now = EaVacationCore.kImportNow, Defer = EaVacationCore.kImportDefer, NotHere = EaVacationCore.kImportNotHere;
        Check(EaVacationCore.DeferVerdict(true, true, false, true, false, false, false) == Defer, "defer: same-world id finds nothing, Sim alive but not instantiated");
        Check(EaVacationCore.DeferVerdict(true, true, false, true, false, false, true) == NotHere, "final try: imported as a Sim of another world");
        Check(EaVacationCore.DeferVerdict(true, true, false, true, true, false, false) == Now, "dead Sim: EA's cancel");
        Check(EaVacationCore.DeferVerdict(true, true, false, false, false, false, false) == Now, "description gone: EA's cancel");
        Check(EaVacationCore.DeferVerdict(true, true, false, true, false, true, false) == Now, "Sim instantiated: RefreshId's case");
        Check(EaVacationCore.DeferVerdict(true, true, true, true, false, false, false) == Now, "id finds an object: EA / RefreshId");
        Check(EaVacationCore.DeferVerdict(true, false, false, true, false, false, false) == Now, "other world: EA's own cross-world import");
        Check(EaVacationCore.DeferVerdict(false, true, false, true, false, false, false) == Now, "no id: EA");
        Check(EaVacationCore.Combine(Now, Defer) == Defer && EaVacationCore.Combine(Defer, NotHere) == Defer, "either side waits: defer");
        Check(EaVacationCore.Combine(NotHere, Now) == NotHere && EaVacationCore.Combine(Now, Now) == Now, "combine not-here / now");

        // a held import must not expire by the wait: HeldNotExpired(exportedTicks, heldAt)
        Check(!EaVacationCore.HeldNotExpired(0, 0) && !EaVacationCore.HeldNotExpired(0, 500), "held: no time limit is ExpiryApplies' case");
        Check(!EaVacationCore.HeldNotExpired(499, 500), "held: expired before it was held stays expired");
        Check(EaVacationCore.HeldNotExpired(500, 500), "held: the time it was read at does not expire by the wait");
        Check(EaVacationCore.HeldNotExpired(501, 500), "held: a later time limit does not expire by the wait");
        Check(!EaVacationCore.RefreshId(true, false, true, false, false, false), "other world: EA's own path");

        Check(!EaVacationCore.ExpiryApplies(0), "tick 0 = no time-based timeout");
        Check(EaVacationCore.ExpiryApplies(1) && EaVacationCore.ExpiryApplies(long.MaxValue), "real deadlines checked");
        Check(EaVacationCore.PadLength(3, 3) == -1 && EaVacationCore.PadLength(3, 0) == -1, "3 states cover 3 events: no pad");
        Check(EaVacationCore.PadLength(3, 4) == 4 && EaVacationCore.PadLength(3, 7) == 7, "4+ events: padded to the event count");

        for (int m = 0; m < 16; m++)
            for (int teens = 0; teens < 3; teens++)
            {
                bool picked = B(m, 0), alive = B(m, 1), all = B(m, 2), alarm = B(m, 3);
                int want = picked ? (alive ? EaVacationCore.kRepairNone : all ? EaVacationCore.kRepairEnd : EaVacationCore.kRepairBringBack)
                    : teens == 0 || !alarm ? EaVacationCore.kRepairBringBack : EaVacationCore.kRepairNone;
                Check(EaVacationCore.Repair(picked, alive, all, alarm, teens) == want, "repair " + m + "/" + teens);
            }
        Check(EaVacationCore.Repair(true, false, true, false, 1) == EaVacationCore.kRepairEnd, "NRE in pickup Dispose before Destroy: trip ended");
        Check(EaVacationCore.Repair(false, false, false, true, 1) == EaVacationCore.kRepairNone, "healthy trip untouched");
        Check(EaVacationCore.Repair(false, false, false, true, 0) == EaVacationCore.kRepairBringBack, "no teen left");

        Fixes.Test(Check);

        Console.WriteLine(sFails == 0 ? "vacation: PASS" : "vacation: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
