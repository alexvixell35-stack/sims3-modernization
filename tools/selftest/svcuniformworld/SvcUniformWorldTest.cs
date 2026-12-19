using System;
using Ts3Fixes;

// Offline checks of SuwCore (svcuniformworld, docs/2161).
static class SvcUniformWorldTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        int[] vac = { SuwCore.kEgypt, SuwCore.kChina, SuwCore.kFrance };
        foreach (int w in vac)
        {
            Check(SuwCore.Drop("Repairman", w, "", ""), w + ": both empty is dropped");
            Check(SuwCore.Drop("Maid", w, null, null), w + ": both null is dropped");
            Check(!SuwCore.Drop("Repairman", w, "m", "f"), w + ": a world outfit stays");
            Check(!SuwCore.Drop("Repairman", w, "m", ""), w + ": half a row stays (EA never stores it)");
            Check(!SuwCore.Drop("Repairman", w, "", "f"), w + ": half a row stays (EA never stores it)");
            Check(!SuwCore.Drop("Bartender", w, "", ""), w + ": the Bartender is left alone");
            Check(!SuwCore.Drop(null, w, "", ""), w + ": no NPC name, nothing dropped");
        }
        Check(!SuwCore.Drop("Repairman", SuwCore.kDefault, "", ""), "the default entry is never dropped");
        Check(!SuwCore.Drop("Repairman", 140106580, "", ""), "other worlds (FutureWorld etc.) are left to EA");
        Check(!SuwCore.Drop("Repairman", 0, "", ""), "world 0 is left to EA");
        Check(SuwCore.HasDefault(true, 2, "m", "f"), "a full default row is a fallback");
        Check(!SuwCore.HasDefault(false, 0, null, null), "no default row: spec left alone");
        Check(!SuwCore.HasDefault(true, 2, "", "f") && !SuwCore.HasDefault(true, 2, "m", ""), "half a default row: spec left alone");
        Check(!SuwCore.HasDefault(true, 1, "m", "f"), "a default row of another shape: spec left alone");
        Console.WriteLine("svcuniformworld: " + (sRun - sFail) + "/" + sRun + " checks passed");
        return sFail == 0 ? 0 : 1;
    }
}
