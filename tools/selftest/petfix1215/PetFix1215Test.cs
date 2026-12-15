using System;
using Ts3Fixes;

// Offline checks of PetFix1215Core (mods/ts3fixes/src/PetFix1215Core.cs, docs/2066). EA's (MaxWeight, MaxWeight) as the mutant.
static class PetFix1215Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        Check(PetFix1215Core.MinWeightArg(true, 2, 10) == 2, "on: the data row's min weight");
        Check(PetFix1215Core.MinWeightArg(false, 2, 10) == 10, "off: EA's max weight");
        Check(PetFix1215Core.MinWeightArg(true, 10, 10) == 10, "equal min and max: unchanged");
        Console.WriteLine("petfix1215: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
