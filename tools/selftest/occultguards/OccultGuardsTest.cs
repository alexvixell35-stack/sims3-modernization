using System;
using Ts3Fixes;

// Offline self-check of OccultGuardsCore (docs/2095).
static class OccultGuardsTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        const int Ea = OccultGuardsCore.kEa, Fix = OccultGuardsCore.kFix, Would = OccultGuardsCore.kWould;
        // Wings(on, wingsNull)
        Check(OccultGuardsCore.Wings(true, false) == Ea, "wings there: EA");
        Check(OccultGuardsCore.Wings(true, true) == Fix, "no wings, on: guarded");
        Check(OccultGuardsCore.Wings(false, true) == Would, "no wings, off: would");

        // GhostAlarm(on, valid, inGlobal)
        Check(OccultGuardsCore.GhostAlarm(true, false, false) == Ea, "no handle");
        Check(OccultGuardsCore.GhostAlarm(true, true, false) == Ea, "urn's own (lot) alarm: left to EA");
        Check(OccultGuardsCore.GhostAlarm(true, true, true) == Fix, "ghost's return alarm: removed");
        Check(OccultGuardsCore.GhostAlarm(false, true, true) == Would, "ghost's return alarm, off: would");

        // AddWillFail(type, ep7, stylee, proprietor, alien, ghost, pregnant)
        const int V = OccultGuardsCore.kVampire, W = OccultGuardsCore.kWerewolf, F = OccultGuardsCore.kFairy, Wi = OccultGuardsCore.kWitch;
        Check(!OccultGuardsCore.AddWillFail(V, true, false, false, false, false, false), "plain Sim to vampire: ok");
        Check(OccultGuardsCore.AddWillFail(V, true, false, false, false, false, true), "pregnant to vampire: fails");
        Check(OccultGuardsCore.AddWillFail(V, true, false, false, false, true, false), "ghost to vampire: fails");
        Check(!OccultGuardsCore.AddWillFail(V, false, false, false, false, false, false), "vampire needs no EP7 (Late Night)");
        Check(!OccultGuardsCore.AddWillFail(W, true, false, false, false, false, true), "pregnant to werewolf: EA's CanAdd allows it");
        Check(OccultGuardsCore.AddWillFail(W, false, false, false, false, false, false), "werewolf without EP7: fails");
        Check(OccultGuardsCore.AddWillFail(Wi, false, false, false, false, false, false), "witch without EP7: fails");
        Check(!OccultGuardsCore.AddWillFail(F, true, false, false, false, false, false), "fairy with EP7: ok");
        Check(OccultGuardsCore.AddWillFail(F, true, true, false, false, false, false), "stylist target: fails");
        Check(OccultGuardsCore.AddWillFail(Wi, true, false, true, false, false, false), "proprietor: fails");
        Check(OccultGuardsCore.AddWillFail(W, true, false, false, true, false, false), "alien: fails");
        Check(!OccultGuardsCore.AddWillFail(0x800, false, true, true, true, true, true), "mermaid: not this rule's, EA unchanged");

        Console.WriteLine(sFails == 0 ? "occultguards selftest: ok" : "occultguards selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
