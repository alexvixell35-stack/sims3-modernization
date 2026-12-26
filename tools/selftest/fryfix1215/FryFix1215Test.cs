using System;
using Ts3Fixes;

// Offline checks of FairyFix1215Core (mods/ts3fixes/src/FairyFix1215Core.cs, docs/2059). EA's own formulas as mutants.
static class FryFix1215Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        float[] pristine = new float[] { 100f, 50f, 25f };
        // mutant (EA): the callback zeroes the static array itself
        float[] live = (float[])pristine.Clone();
        live[1] = 0f;
        Check(FairyFix1215Core.Differs(live, pristine), "mutant (EA): a zeroed element differs from the load-time copy");
        // fix: the callback works on a clone, the live array stays
        float[] live2 = (float[])pristine.Clone();
        float[] clone = (float[])live2.Clone();
        clone[0] = 0f; clone[1] = 0f;
        Check(!FairyFix1215Core.Differs(live2, pristine), "fix: the live array is untouched by the clone's zeros");
        Check(!FairyFix1215Core.Differs(null, pristine) && !FairyFix1215Core.Differs(live, new float[2]), "null or other length: nothing to repair");
        // party mood
        Check(FairyFix1215Core.Undo(true, false) == 0 && FairyFix1215Core.Undo(true, true) == 0, "guest: entry stays");
        Check(FairyFix1215Core.Undo(false, false) == 1, "non-guest without entry: remove EA's new one");
        Check(FairyFix1215Core.Undo(false, true) == 2, "non-guest with entry: old value back");
        Console.WriteLine("fryfix1215: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
