using System;
using Ts3Fixes;

// Offline checks of PlumbotFix1215Core (mods/ts3fixes/src/PlumbotFix1215Core.cs, docs/2058).
static class BotFix1215Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        object old = new object(), fresh = new object();
        // EA's AddTraitChip: the fresh chip replaces the old one in the name table, the old stays in its slot
        Check(PlumbotFix1215Core.IsGhost(old, fresh), "mutant (EA): the old chip left in its slot is a ghost");
        Check(!PlumbotFix1215Core.IsGhost(fresh, fresh), "the installed chip is no ghost");
        Check(!PlumbotFix1215Core.IsGhost(null, fresh), "an empty slot is no ghost");
        Check(PlumbotFix1215Core.SkipAdd(true, true) && !PlumbotFix1215Core.SkipAdd(true, false) && !PlumbotFix1215Core.SkipAdd(false, true), "skip only with the fix on and a chip installed");
        Check(PlumbotFix1215Core.SetHappyTrait(false, true), "EA added Happy mode: set the trait");
        Check(!PlumbotFix1215Core.SetHappyTrait(true, true) && !PlumbotFix1215Core.SetHappyTrait(false, false), "no change by EA: leave the traits");
        Console.WriteLine("botfix1215: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
