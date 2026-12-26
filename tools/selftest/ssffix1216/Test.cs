using System;
using Ts3Fixes;

// Offline checks of SaveStaleFlag1216Core (mods/ts3fixes/src/SaveStaleFlag1216Core.cs, docs/2074). EA's unconditional keep (on = false) as the mutant.
static class SsfFix1216Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        Check(SaveStaleFlag1216Core.ShouldClear(true, true), "on, stale flag: cleared");
        Check(!SaveStaleFlag1216Core.ShouldClear(true, false), "on, flag false: untouched");
        Check(!SaveStaleFlag1216Core.ShouldClear(false, true), "off: EA's stale flag stays");
        Check(!SaveStaleFlag1216Core.ShouldClear(false, false), "off, flag false: untouched");
        Console.WriteLine("ssffix1216: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
