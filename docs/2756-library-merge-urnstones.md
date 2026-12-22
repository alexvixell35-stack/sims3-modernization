# 2756. Edit Town library merge: urnstone fixup skipped, dialog left up on a throw (libmergeurns, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `libmergeurns` (tuning `kLibMergeUrns`), default ON: an EA bug fix that applies EA's own rule from the place path, plus a guard. Source: `mods/ts3fixes/src/LibMergeUrns.cs`. Counters 28864-28871.

## Cause

[verified, decompiled `BinCommon`, `SimDescription`, `Household`]

1. Placing a library household on a lot (`BinCommon.PlaceFromExportBin`) runs `CreateActors`, `CreateInventories`, `UpdateImportedUrnstones`, `PostImport`.
2. `UpdateImportedUrnstones` does two things for the urns the Sims carry:
   - a ghost member's own urn is re-linked to the new description of that Sim;
   - every other urn's dead Sim gets an id that is unique in this town (`MakeUniqueId` + `Household.AddOldIdToDescription`).
3. Merging a library household into a household on a lot (`BinCommon.MergeHouseholdFromExportBin`, 3 arguments, called from `EditTownModel`) runs `CreateActors`, `CreateFamilyInventories`, `MoveInventoryInto`, `PostImport`, `AddSim`, `CreateSimInventories`, `PlaceSims`. It never calls the urn fixup.
4. So after a merge a playable ghost's urn still points at the stale library copy of that Sim, and a carried urn's dead Sim can share its id with a Sim or MiniSim already in the town (the wrong Sim is found by id).
5. Same method: it shows the "Processing" dialog and closes it only on its last line, with no `try / finally`. A throw in between leaves the dialog up.

## Fix

- Right after EA's `CreateSimInventories` inside the merge, the two rules of step 2 run for the merged Sims' inventories. EA's `UpdateImportedUrnstones` itself is not called: it also walks every Sim of the household and every urn on the lot, which in a merge are the town's own residents and graves. An id changes only when EA's own test `IsSimDescriptionIdUnique` says it is taken.
- When the merge throws, the dialog is closed and the old-id map is cleared (the two unconditional lines of EA's tail), then the exception goes on to the caller unchanged.

Scope: Edit Town only; it does not touch save or load code. Both hooks (`MergeHouseholdFromExportBin`, `CreateSimInventories`) go in only when the switch is on at load; the second acts only inside a merge.

Not done: the merge path also never re-links the genealogy of a carried urn's dead Sim (the place path does it in `PostImport` through the old-id map). That needs the map of the whole import and is left as a lead.

Rethrow (2026-12-22): with the switch on, the clean-up ran in a `try` inside the `catch`. The game's Mono then drops the pending exception,
and `throw;` raised `ExecutionEngineException` instead of the merge's own (docs/8100, `fix/hookoffpath`). The clean-up is a method of its
own now, so the exception does go on unchanged.

## Counters

| Slot | Meaning |
|---|---|
| 28864 | would: switch off, a carried urn the merge left stale, or a merge that threw |
| 28865 | fixed: urn re-linked, a taken id made unique, or the dialog closed on a throw |
| 28866 | errors |
| 28867-28871 | spare |

## Proof status

Not run in game yet. Forced repro `libmergeurns-force` (queue `tools/harness/queues/force-libmergeurns-1222.json`) is built but not yet run.

The harness cannot drive the Edit Town library merge. The repro builds the one state the id rule changes on a throw-away object: a new `SimDescription` (in no household; no urn object is made) with the id of an NPC in the world, and runs the fix's id step. Off: the id stays taken (would 28864). On: the id is unique and the town Sim's id is untouched (fixed 28865). The ghost re-link rule is covered by rule rows in the same step; the dialog guard is covered by the code path only.

## Siblings checked

- `UpdateImportedUrnstones` callers: only the place path. The 2-argument `MergeHouseholdFromExportBin` overload calls itself and has no caller (docs/582 lead 13).
- `ProgressDialog.Show` without `try / finally`: EA never uses one. A scan finds 72 `Show` sites and none closes in a `finally`. Most are short UI steps (CAS, build / buy). The long ones with game logic in between are leads, not fixed here: `EditTownModel` (evict / place around line 1041 of the decompile), `BinCommon.PlaceLotContents`, `GameplayMovingModel` (move confirm), `OptionsModel`, `BlueprintController`.

## Overlap

docs/582 lead 13 (the uncalled overload) and docs/598 (scan row only). No fix or open PR touches this method.
