# 2755. Move to a new town: the household export is made even when EA's catch-all skipped it (worldmoveexport, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `worldmoveexport` (tuning `kWorldMoveExport`), default ON (crash guard). Source: `mods/ts3fixes/src/WorldMoveExport.cs`. Counters 47040-47047.

**This touches the maintainer's world-move path. It needs the maintainer's review before merge.** It is written as a narrow guard: the move is not cancelled, restructured or reordered.

## Cause

[verified, decompiled `GameStates.MoveToWorld`]

1. "Move to a new town" runs `GameStates.MoveToWorld` as a one-shot task. Inside one `try { } catch (Exception) { }` it closes dialogs, puts up the loading screen, packs the furniture (`GameplayMovingModel.PackFurniture`) and, as its last two statements, exports the household (`Bin.ExportHousehold`) and stores the export-bin id in `MovingWorldData.binExportId`.
2. After the catch it always requests the `MoveOtherWorld` state.
3. One exception before the export (one piece of furniture that fails to pack, a loading-screen call) skips it. The new town opens with no household to place. The family survives only if the player saved when asked.

## Guard

After EA's `MoveToWorld` returns (the state change is only requested at that point, not yet made): when the move data has a household and `binExportId` is still 0, EA's own two export statements run once more, for the same household with the same arguments, and the id is stored. A move whose export worked is not touched.

## Left alone on purpose

- If the second export fails too (returns nothing or throws), nothing else is done: the move goes on as EA has it. Counted (47043) and logged. Cancelling the move at that point (clearing the move data, restoring the scene) would be a restructure and is left to the maintainer.
- Furniture that was only partly packed when `PackFurniture` threw is exported as it is.
- `EditOtherTownSwitchWorlds` and the `SwitchWorlds` branches ignore the `SaveTravel` error code in the same way; that is the save-write area and is not touched.

## Counters

| Slot | Meaning |
|---|---|
| 47040 | would: switch off, and a world move went on with no exported household |
| 47041 | fixed: the export made after EA's skipped one |
| 47042 | errors in the guard itself |
| 47043 | second export failed too (left to EA) |
| 47044 | world moves seen |
| 47045-47047 | spare |

In normal play 47044 counts moves and the rest stay 0.

## Proof status

Not run in game yet. No forced repro: it needs a real world move with a step that throws before the export; a harness job cannot force a world move, and a forced export would write to the library bin. `worldmoveexport` is listed in `fix-repro-check` EXEMPT with that reason. Offline: the rule (`WmxPlan`) is checked by `Fixes.WorldMoveExportCheck("run")`; build, refs-resolve-check, swap-stack-audit, tuned-gate-check and hookbodies pass.

## Siblings checked

`GameStates.ImportTravellingHousehold` (trip home) has the same catch-all shape with a worse outcome: docs/2748 (`tripimportguard`).

## Overlap

None found: #1117 / #1123 (move fixes) and `MoveApplyGuard.cs` act on the in-town move model, not on `GameStates.MoveToWorld`.
