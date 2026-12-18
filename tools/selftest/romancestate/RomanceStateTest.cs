using System;
using Ts3Fixes;

// Offline self-check of RomanceStateCore (docs/2083).
static class RomanceStateTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        int off = RomanceStateCore.Mode(false, false), npc = RomanceStateCore.Mode(true, false), all = RomanceStateCore.Mode(false, true);
        Check(off == RomanceStateCore.kCount, "both off: count only");
        Check(npc == RomanceStateCore.kNpc, "romancestate: NPC pairs");
        Check(all == RomanceStateCore.kAll && RomanceStateCore.Mode(true, true) == RomanceStateCore.kAll, "romancestatehh: EA's whole pass");

        Check(RomanceStateCore.Decide(false, false, false, npc) == RomanceStateCore.kEa, "not romantic: nothing");
        Check(RomanceStateCore.Decide(true, true, false, npc) == RomanceStateCore.kEa, "state there: nothing");
        Check(RomanceStateCore.Decide(true, false, false, npc) == RomanceStateCore.kMake, "NPC pair without a state: made");
        Check(RomanceStateCore.Decide(true, false, true, npc) == RomanceStateCore.kKept, "household pair, romancestate only: kept");
        Check(RomanceStateCore.Decide(true, false, false, off) == RomanceStateCore.kWould, "switch off: would");
        Check(RomanceStateCore.Decide(true, false, true, off) == RomanceStateCore.kKept, "switch off, household: not counted as would");
        Check(RomanceStateCore.Decide(true, false, false, all) == RomanceStateCore.kKept && RomanceStateCore.Decide(true, false, true, all) == RomanceStateCore.kKept, "whole pass: EA makes them");

        Check(RomanceStateCore.SlateNeedsState(true, false, true), "Clean Slate, spouse without a state, hh on: make it");
        Check(!RomanceStateCore.SlateNeedsState(true, true, true), "state there: EA");
        Check(!RomanceStateCore.SlateNeedsState(false, false, true), "no spouse relationship: EA");
        Check(!RomanceStateCore.SlateNeedsState(true, false, false), "hh off: EA");

        Console.WriteLine(sFails == 0 ? "romancestate selftest: ok" : "romancestate selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
