using System;
using Ts3Fixes;

// Offline checks of GhostHunterFix1215Core (mods/ts3fixes/src/GhostHunterFix1215Core.cs, docs/2069). EA's unconditional keep (on = false) as the mutant.
static class GhhFix1215Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        bool rm;
        Check(GhostHunterFix1215Core.CountAfterSetup(true, false, 0, 1, out rm) == 0 && rm, "failed first setup: count 0, interaction removed");
        Check(GhostHunterFix1215Core.CountAfterSetup(true, false, 2, 3, out rm) == 2 && !rm, "failed with another job live: count back, interaction stays");
        Check(GhostHunterFix1215Core.CountAfterSetup(false, false, 0, 1, out rm) == 1 && !rm, "off: EA's leak");
        Check(GhostHunterFix1215Core.CountAfterSetup(true, true, 0, 1, out rm) == 1 && !rm, "setup ok: kept (ShutDown lowers it)");
        Check(GhostHunterFix1215Core.CountAfterSetup(true, false, -1, 5, out rm) == 5 && !rm, "not a GhostlyPresence job: untouched");
        Check(GhostHunterFix1215Core.CountAfterSetup(true, false, 1, 1, out rm) == 1 && !rm, "count not raised in this call: untouched");
        Console.WriteLine("ghhfix1215: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
