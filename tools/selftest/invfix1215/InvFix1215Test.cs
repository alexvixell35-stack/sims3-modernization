using System;
using Ts3Fixes;

// Offline checks of InventingFix1215Core (mods/ts3fixes/src/InventingFix1215Core.cs, docs/2061). EA's own formulas as mutants.
static class InvFix1215Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // sculpt sim: mutant (EA) charges nothing at all
        Check(InventingFix1215Core.SculptCharge(false, false, 150f, true, true, false) == 150, "fix: Sculpt Sim charges the material cost");
        Check(InventingFix1215Core.SculptCharge(true, false, 150f, true, true, false) == 0, "prolific sculptor: free, as in EA's CreateSculpture");
        Check(InventingFix1215Core.SculptCharge(false, true, 8f, true, true, false) == 0, "metal: no scrap list in Sculpt Sim, nothing charged");
        Check(InventingFix1215Core.SculptCharge(false, false, 150f, true, false, false) == 0 && InventingFix1215Core.SculptCharge(false, false, 150f, true, true, true) == 0, "failed add or exit reason: no charge");
        Check(InventingFix1215Core.SculptCharge(false, false, 150f, false, true, false) == 0, "CreateSculpture's own call (no Sim sculpture): EA charged already");
        // time machine: mutant (EA) returns the rolled outcome whatever the handler said
        int none = 6;
        Check(InventingFix1215Core.PastOutcome(0, false, none) == none, "fix: a handler that said false gives None");
        Check(InventingFix1215Core.PastOutcome(3, true, none) == 3, "a handler that said true keeps the outcome");
        // scrap
        Check(InventingFix1215Core.OrphanScrap(false, false), "out of the inventory and alive: orphan");
        Check(!InventingFix1215Core.OrphanScrap(false, true) && !InventingFix1215Core.OrphanScrap(true, false), "still held or already destroyed: leave");
        Console.WriteLine("invfix1215: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
