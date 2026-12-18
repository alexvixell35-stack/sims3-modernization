using System;
using Ts3Fixes;

// Offline self-check of AffairAccuseCore (docs/2084).
static class AffairAccuseTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        const int Ea = AffairAccuseCore.kEa, Park = AffairAccuseCore.kPark, MA = AffairAccuseCore.kMaskA, MB = AffairAccuseCore.kMaskB,
            FAB = AffairAccuseCore.kMaskAutoAtoB, FBA = AffairAccuseCore.kMaskAutoBtoA;
        // Decide(aCheats, bCheats, aOngoing, bOngoing, autoAtoB, autoBtoA)
        Check(AffairAccuseCore.Decide(false, false, false, false, false, false) == Ea, "nobody cheats: EA (its body removes the listener)");
        Check(AffairAccuseCore.Decide(true, false, true, false, false, false) == Ea, "A's affair goes on: EA unchanged");
        Check(AffairAccuseCore.Decide(true, false, true, false, false, true) == Ea, "B told about A's ongoing affair: EA's auto push stays");
        Check(AffairAccuseCore.Decide(true, false, false, false, false, false) == Park, "A's affair over: park");
        Check(AffairAccuseCore.Decide(true, false, false, false, false, true) == Park, "A's affair over, B was told: park, no auto push");
        Check(AffairAccuseCore.Decide(true, true, true, false, false, false) == MB, "A ongoing, B's old affair: hide B's mark");
        Check(AffairAccuseCore.Decide(true, true, false, true, false, false) == MA, "B ongoing, A's old affair: hide A's mark");
        Check(AffairAccuseCore.Decide(true, true, true, true, false, false) == Ea, "both ongoing: EA");
        Check(AffairAccuseCore.Decide(true, true, true, false, true, false) == (MB | FAB), "A ongoing, stale 'A accuses B' flag (B's affair over): hidden");
        Check(AffairAccuseCore.Decide(true, true, false, true, false, true) == (MA | FBA), "B ongoing, stale 'B accuses A' flag: hidden");
        Check(AffairAccuseCore.Decide(true, false, true, false, true, false) == FAB, "A ongoing, flag for a B affair that is not there: hidden");

        // UsedAutoFlag(pushed, autoAtoB, autoBtoA): EA reads AtoB first
        Check(AffairAccuseCore.UsedAutoFlag(false, true, true) == 0, "no push: nothing cleared");
        Check(AffairAccuseCore.UsedAutoFlag(true, true, true) == FAB, "push, both flags: AtoB (EA's order)");
        Check(AffairAccuseCore.UsedAutoFlag(true, false, true) == FBA, "push, BtoA only");
        Check(AffairAccuseCore.UsedAutoFlag(true, false, false) == 0, "chance push: no flag to clear");

        Console.WriteLine(sFails == 0 ? "affairaccuse selftest: ok" : "affairaccuse selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
