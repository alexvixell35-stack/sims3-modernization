using System;
using Ts3Fixes;

// Offline checks of FirePoolCore (mods/ts3fixes/src/FirePoolCore.cs, docs/2367).
static class FirePoolTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        Check(FirePoolCore.SwallowFireThrow(true, true, false), "repoman whose situation ended: reaction ends");
        Check(!FirePoolCore.SwallowFireThrow(true, true, true), "situation still there: rethrown");
        Check(!FirePoolCore.SwallowFireThrow(true, false, false), "no service at the start: rethrown");
        Check(!FirePoolCore.SwallowFireThrow(false, true, false), "off: rethrown (EA)");
        Check(FirePoolCore.RepoInit(true, true, true) == 1, "rescheduled + fire: leave");
        Check(FirePoolCore.RepoInit(false, true, true) == 2, "off: would leave");
        Check(FirePoolCore.RepoInit(true, true, false) == 0, "first visit + fire: EA pushes the fire reaction");
        Check(FirePoolCore.RepoInit(true, false, true) == 0, "no fire: EA repossesses");
        Check(FirePoolCore.PoolRescue(true, true, true, true, true, true), "stray pet in distress: rescued to the lot");
        Check(!FirePoolCore.PoolRescue(true, true, false, true, true, true), "pet with a home: rethrown");
        Check(!FirePoolCore.PoolRescue(true, false, true, true, true, true), "not a pet: rethrown");
        Check(!FirePoolCore.PoolRescue(true, true, true, false, true, true), "not swimming: rethrown");
        Check(!FirePoolCore.PoolRescue(true, true, true, true, false, true), "no distress: rethrown");
        Check(!FirePoolCore.PoolRescue(true, true, true, true, true, false), "world lot: rethrown");
        Check(!FirePoolCore.PoolRescue(false, true, true, true, true, true), "off: rethrown");
        Console.WriteLine("firepool: " + (sRun - sFail) + "/" + sRun + " checks pass");
        return sFail == 0 ? 0 : 1;
    }
}
