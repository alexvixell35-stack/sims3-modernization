using System;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;

namespace Ts3Fixes
{
    // petsavechess (tuning kPetSaveChess, off by default; docs/2172). EA bug fix in the Grim Reaper situation, exact for
    // every Sim.
    //
    // GrimReaperSituation [verified, decompiled + ilspycmd]: ReapSoul.Run offers "Challenge Death to Chess" during the reap
    // and, after the reap social, rolls a BFF pet as the saviour (CheckAndSetPetSavior) without looking at ChessOpponent.
    // CheckIfEveryoneIsReaped then runs the chess match first. ClearChessData (after the match, or when it fails) sets
    // LastGraveCreated to null and calls CheckIfEveryoneIsReaped again, which enters PetSaveFromDeath while PetSavior is
    // still set. PetSaveFromDeath.Init starts with parent.LastGraveCreated.AddToUseList: a null reference, so the pet save
    // never runs and the situation is left in a state with nothing pushed (the reaper stays on the lot).
    // Fix: when PetSaveFromDeath starts with no grave (or a grave with no dead Sim), the pet save is dropped (PetSavior =
    // null, nothing of it had started) and EA's CheckIfEveryoneIsReaped picks the next state (reap, soda, socialize or
    // leave). The chess result stands: a lost match already brought the Sim back, a won match keeps the death.
    // Counters: [11300] pet saves dropped with no grave, [11301] errors (EA's Init runs), [16230] would-fix: the same case with
    // the switch off (EA's Init runs and throws; repro-1221).
    // Check: tools/selftest/petsavechess (PetSaveChessCore).
    public static partial class Fixes
    {
        static void ApplyPetSaveChess()
        {
            Patch(typeof(GrimReaperSituation.PetSaveFromDeath), "Init", typeof(PscInitHook), "InitHook", "InitOrig");
        }

        public class PscInitHook
        {
            public void InitHook(GrimReaperSituation parent)
            {
                if (ShortcutOn("petsavechess") && parent != null && parent.Worker != null)
                {
                    bool drop = false;
                    try
                    {
                        Urnstone grave = parent.LastGraveCreated;
                        drop = PetSaveChessCore.DropPetSave(true, grave != null, grave != null && grave.DeadSimsDescription != null);
                        if (drop) parent.PetSavior = null;
                    }
                    catch (Exception) { PatchCounters()[11301]++; drop = false; }
                    if (drop)
                    {
                        PatchCounters()[11300]++;
                        parent.CheckIfEveryoneIsReaped(parent.Worker, 0f);  // EA's next step, as ClearHarassData ends
                        return;
                    }
                }
                else if (parent != null && parent.Worker != null)
                {
                    // off path (repro-1221): count what the fix would drop, read only; EA's Init runs as before
                    try
                    {
                        Urnstone grave = parent.LastGraveCreated;
                        if (PetSaveChessCore.DropPetSave(true, grave != null, grave != null && grave.DeadSimsDescription != null)) PatchCounters()[16230]++;
                    }
                    catch (Exception) { PatchCounters()[11301]++; }
                }
                InitOrig(parent);
            }
            public void InitOrig(GrimReaperSituation parent) { } // receives GrimReaperSituation.PetSaveFromDeath.Init's original body
        }
    }
}
