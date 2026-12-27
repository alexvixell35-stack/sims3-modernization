using System;
using Ts3Fixes;

// Offline checks of DaycareFix1215Core (mods/ts3fixes/src/DaycareFix1215Core.cs, docs/2065). EA's unconditional clear as the mutant.
static class DcrFix1215Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // child 1 (id 11) is removed while child 2 (id 22) is the problem child: EA leaves 0
        Check(DaycareFix1215Core.IdAfterCleanup(true, 22UL, 0UL, 11UL) == 22UL, "another child's id survives");
        Check(DaycareFix1215Core.IdAfterCleanup(false, 22UL, 0UL, 11UL) == 0UL, "switch off: EA's clear");
        Check(DaycareFix1215Core.IdAfterCleanup(true, 11UL, 0UL, 11UL) == 0UL, "the problem child itself: cleared");
        Check(DaycareFix1215Core.IdAfterCleanup(true, 0UL, 0UL, 11UL) == 0UL, "no problem child: stays 0");
        Check(DaycareFix1215Core.IdAfterCleanup(true, 22UL, 33UL, 11UL) == 33UL, "EA left a value: kept as is");
        Console.WriteLine("dcrfix1215: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
