using System;
using Ts3Fixes;

// Offline checks of Sib1205Core (docs/982): who the stale-entry fixes act for, and when watchfirefail takes a Sim off.
static class Sib1205Test
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        Check(!Sib1205Core.Acts(false, true, false), "off: never, even with the household gate on");
        Check(Sib1205Core.Acts(true, false, false), "on: an NPC");
        Check(!Sib1205Core.Acts(true, false, true), "on, no household gate: a household Sim is left to EA");
        Check(Sib1205Core.Acts(true, true, true), "on with the household gate: a household Sim");

        Check(Sib1205Core.WfRemove(true, true, false), "Run returned false (walk failed or cancelled): taken off");
        Check(Sib1205Core.WfRemove(true, false, false), "Run threw (reset): taken off");
        Check(!Sib1205Core.WfRemove(true, true, true), "Run watched (true): EA's list left as it is");
        Check(!Sib1205Core.WfRemove(false, true, false), "switch off or gate refuses: EA");

        Check(Sib1205Core.WjDrop(false) && !Sib1205Core.WjDrop(true), "waterjumpgone: a queued Drink's Cleanup leaves the entry while another Drink of the Sim runs (#944)");

        Console.WriteLine("sib1205: " + (sRun - sFail) + "/" + sRun + " ok");
        return sFail == 0 ? 0 : 1;
    }
}
