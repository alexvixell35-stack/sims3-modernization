using System;
using Ts3Fixes;

// Offline checks of GemFix1215Core (mods/ts3fixes/src/GemFix1215Core.cs, docs/2070). EA's own formula as the mutant.
static class GemFix1215Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // mutant (EA, null actor): (int)(cost * multiplier), no modifier
        int ea = (int)((float)1000 * 1.5f);
        Check(ea == 1500, "EA's null-actor cost is 1500");
        Check(GemFix1215Core.CutCost(1000, 1.5f, 1f) == 2500, "Gatherer: 1000 * (1.5 + 1) = 2500");
        Check(GemFix1215Core.CutCost(1000, 1.5f, 0.25f) == 1750, "modifier 0.25: 1750");
        Check(GemFix1215Core.CutCost(1000, 1.5f, 0f) == ea, "modifier 0: EA's number");
        Check(GemFix1215Core.CutCost(999, 1.1f, 0.5f) == (int)(999f * 1.6f), "truncates like EA's (int) cast");
        Check(GemFix1215Core.CutCost(0, 2f, 1f) == 0, "a worthless gem stays 0");
        // when the post-hook corrects
        Check(GemFix1215Core.Corrects(false, true, 1f), "no actor, registered Gatherer: corrected");
        Check(!GemFix1215Core.Corrects(true, true, 1f), "EA had the actor (CutGemWithRandomCut): its own branch ran, no second pass");
        Check(!GemFix1215Core.Corrects(false, false, 1f), "registered Sim without the trait: nothing");
        Check(!GemFix1215Core.Corrects(false, true, 0f), "tuned modifier 0: nothing to add");
        Console.WriteLine("gemfix1215: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
