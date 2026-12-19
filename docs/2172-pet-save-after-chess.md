# 2172: Pet save after a chess match with Death (`petsavechess`)

**Status:** built from code (decompiled + ilspycmd), offline self-check, not run in game. Default off.

## Bug

`GrimReaperSituation` (Sims3GameplaySystems):

- `ReapSoul.Run` adds "Challenge Death to Chess" to the reaper during the reap social (any death but old age). A Sim who
  takes it sets `ChessOpponent`.
- After the social, the same `Run` calls `CheckAndSetPetSavior`: a BFF dog, cat or horse within 50 m may roll to save the
  dead Sim and becomes `PetSavior`. That roll does not look at `ChessOpponent`.
- `CheckIfEveryoneIsReaped` handles the chess match first (`PlayChess`, then `PostChessMatch`). Both the end of the match
  and a failed match call `ClearChessData`, which sets `LastGraveCreated` to null and calls `CheckIfEveryoneIsReaped`
  again.
- `PetSavior` is still set, so the situation enters `PetSaveFromDeath`, whose `Init` starts with
  `parent.LastGraveCreated.AddToUseList(...)`: a null reference. The pet save never runs, nothing is pushed for the reaper,
  and the reaper can stay on the lot.

## Fix

`PetSaveFromDeath.Init` (swap, `PetSaveChess.cs`): with the switch on, when there is no grave or the grave has no dead
Sim, the pet save is dropped (`PetSavior = null`; nothing of it had started) and EA's `CheckIfEveryoneIsReaped(worker)`
picks the next state (reap another Sim, the deadly soda, socialize or leave), the same step EA's `ClearHarassData` ends
with. The chess result stands: a lost match already brought the Sim back as EA does, a won match keeps the death. With a
grave, EA's `Init` runs unchanged.

Counters: 11300 pet saves dropped, 11301 errors (EA's `Init` then runs). Rule: `PetSaveChessCore.DropPetSave`, checked by
`tools/selftest/petsavechess` with EA's behaviour as the mutant.

## Repro (not run)

A household with a BFF dog and a chess table; kill an adult (not old age) near the dog; during the reap social, order
another Sim to "Challenge Death to Chess"; the pet roll is 10 percent plus trait bonuses (a test build may raise
`kMaxPetSaveBaseChance` for the repro only). Off: script error in `PetSaveFromDeath.Init` after the match. On: counter
11300, the reaper socializes or leaves.

## Not changed

No EA values. No household or save data: the switch only skips a state EA cannot run. No overlap found in NRaas source.
