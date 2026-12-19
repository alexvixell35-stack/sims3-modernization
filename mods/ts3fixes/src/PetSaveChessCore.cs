namespace Ts3Fixes
{
    // Game-independent rule of PetSaveChess.cs (docs/2172). Self-check: tools/selftest/petsavechess.
    public static class PetSaveChessCore
    {
        // PetSaveFromDeath.Init needs the grave of the Sim the pet saves (LastGraveCreated, with its dead Sim). After a chess
        // match ClearChessData has set it to null: drop the pet save then (EA's Init would throw on the null grave).
        public static bool DropPetSave(bool on, bool hasGrave, bool graveHasDeadSim)
        {
            return on && !(hasGrave && graveHasDeadSim);
        }
    }
}
