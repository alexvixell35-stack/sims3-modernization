using System;
using Ts3Fixes;

// Offline checks of OldSib1205Core (docs/986): who gnomegrabwalk / snoopleak act for, and how many walk-style requests
// an interaction still holds when it ends.
static class OldSib1205Test
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        Check(!OldSib1205Core.Acts(false, true, false), "off: never, even with the household gate on");
        Check(OldSib1205Core.Acts(true, false, false), "on: an NPC");
        Check(!OldSib1205Core.Acts(true, false, true), "on, no household gate: a household Sim is left to EA");
        Check(OldSib1205Core.Acts(true, true, true), "on with the household gate: a household Sim");

        // GrabAngryGnome: firefighter Run 0 -> 1 and Sneak 0 -> 1; EA takes back Sneak only (the current style)
        Check(OldSib1205Core.Leftover(0, 1) == 1, "Run requested, not taken back: one to release");
        Check(OldSib1205Core.Leftover(0, 0) == 0, "Sneak requested and taken back by EA: nothing");
        Check(OldSib1205Core.Leftover(1, 3) == 2, "route event fired twice: both requests released, the earlier one kept");
        Check(OldSib1205Core.Leftover(2, 1) == 0, "count fell meanwhile (another owner released): nothing");
        Check(OldSib1205Core.Leftover(-1, 2) == 0, "count unreadable at start: nothing");
        Check(OldSib1205Core.Leftover(0, -1) == 0, "count unreadable at end: nothing");
        // SnoopForClues: reset in DoLoop leaves Sneak 0 -> 1; the normal path ends at 0
        Check(OldSib1205Core.Leftover(0, 1) == 1 && OldSib1205Core.Leftover(0, 0) == 0, "snoop: reset path releases one, normal path none");

        Console.WriteLine("oldsib1205: " + (sRun - sFail) + "/" + sRun + " ok");
        return sFail == 0 ? 0 : 1;
    }
}
