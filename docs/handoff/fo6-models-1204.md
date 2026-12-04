# FO-6 handoff: named models (2026-12-04)

Branch `feature/fo6-models-1204` (worktree `prw-fo6`), on `feature/fo4-fo5-1204` (9a778468). Not pushed. Build notes:
docs/358 §11. Every switch default off. Nothing was run in the game.

## Done

- `mods/ts3fixes/src/FarObjClasses.cs`: Plant + HarvestPlant, ObjectSpawner, Wildflower, PreparedFood,
  ServingContainer*, TrashPile / LitterPile, FishingSpot, TreeOfProsperity (9 of 13 classes).
- Selftests in `tools/selftest/farobj` (golden, D2, D5, mutation per class; D9; D11).
- Park-refusal count by class (counters 4840-4859), `FarParkCheck("models")`, in-game vector check at load.
- Queue `tools/harness/queues/fo6-model-blocks-1204.json` (dry-run ok), build set `game-copy/fo6-1204/` (native copied
  from `fo45-1204`; packages from the branch tip).

## Remaining classes (docs/350 §6.2 order)

1. `FishTank`, `FishBowlBase`, fish (row 9, seeded: `dirtExtra` 0x30, `unfedSkew` 0x31, `victim` 0x32). Read first:
   the dirt, hunger and kill alarms and their tuning (`kIntervalToIncreaseDirtiness`,
   `kChanceForAdditionalDirtinessIncrease`, `kTimeForFishToBecomeUnfed`, `kTimeSkewFactor`, `kIntervalToKillFishWhenFilthy`,
   `kIntervalToKillHungryFish`).
2. `PuddleManager` (row 10, closed form + `spread` 0x38): evaporate and spread one-shots; its one-shot has no owner on
   the lot manager (docs/346 §4.4).
3. `Fire`, `Fireplace`, `FireManager` (row 11, `farobjfire`, slots 0x40-0x42): large; docs/331 §4.8. FO-11 may own it.
4. `MinorPet` (row 13): docs/348 Q3 open (death draw).

Per class: read the EA bodies (a sub-agent with the ILSpy tools; do not copy EA code), add `XRow` + `EvalX` to
`FarObjClasses.cs` (name rows `...Row`: a nested class named like an EA type is picked up by the CheckLiveMap
generator), a scenario + golden + mutation line in `FarObjClassTest.cs`, flip `Built` / `BuiltCount`, update the agent
names in `PatchHandlers.cs` only if counters change.

## Also owed before any row may skip a due timer

- FO-7: apply at promote (fields, events, Rearm / Remove, compaction, fallback, D12).
- EA-side readers: object rows at park (J4 + J11 answers per class), tuning (J5, `tuneHash`), frost in the FO-5 history
  ring.
- D10 writer lists per class (IL field-writer scan).

## Gate notes

pr-preflight flags counter ranges 4840-4859 (and FO-4/FO-5's 5180-5199) as outside the contributor range: owner
approval pending, expected.
