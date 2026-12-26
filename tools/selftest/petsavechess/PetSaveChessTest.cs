using System;
using Ts3Fixes;

// Offline checks of PetSaveChessCore (mods/ts3fixes/src/PetSaveChessCore.cs, docs/2172). EA's Init (always runs) as the mutant.
static class PetSaveChessTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // the case: after chess, ClearChessData nulled the grave while PetSavior is still set
        Check(PetSaveChessCore.DropPetSave(true, false, false), "no grave: pet save dropped");
        Check(PetSaveChessCore.DropPetSave(true, true, false), "grave with no dead Sim: dropped");
        Check(!PetSaveChessCore.DropPetSave(true, true, true), "grave with its dead Sim: EA's pet save runs");
        Check(!PetSaveChessCore.DropPetSave(false, false, false), "switch off: EA's Init (mutant) runs");
        // mutant: EA never drops, so the no-grave case reaches the null dereference
        bool eaDrops = false;
        Check(eaDrops != PetSaveChessCore.DropPetSave(true, false, false), "mutant differs on the no-grave case");
        Console.WriteLine("petsavechess: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
