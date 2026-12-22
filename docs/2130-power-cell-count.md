# 2130. Helping the Time Traveler: the power cell count is not saved (powercellcount, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `powercellcount` (tuning `kPowerCellCount`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/PowerCellCount.cs`, check
`Fixes.PowerCellCountCheck run|result`.

## EA's defect

- [verified, decompiled `PowerCell.CollectPowerCell`, `HelpTimeTravelerOpportunity1`] The opportunity counts picked-up
  power cells in the plain static `sPowerCellsCollected`: +1 per pick-up, `kCollectedPowerCells` is sent when it
  reaches `kNumPowerCellsToFixTimePortal` (5), and the progress text prints it.
- The opportunity and the collected cells (in the Sim's inventory) are saved. The count is not. Its only reset is
  `TimePortal.ClearStatics`, which the game calls by reflection on return to the main menu.
- Restart mid-collection: the count is 0 while the collected cells are in the inventory. The progress text shows
  0 of 5 and five more cells have to be picked up.
- Cancel or fail (EA destroys every cell), then take the opportunity again in the same session: the count keeps the
  old pick-ups, so the new run starts part done and completes early.

Dropped from the lead: "a second save starts at the first save's count". `ClearStatics` runs between saves, so that
case does not exist.

## Fix

- World load finished: the count is raised to the number of power cells that are in an inventory. It is never lowered.
- Swap of `HelpTimeTravelerOpportunity1.OnAdded` (runs when the opportunity is taken, not at load): the count is zeroed
  before EA's body.

Nothing new is saved. No tuning value is changed.

## Counters

| Slot | Meaning |
|------|---------|
| 28840 | would: switch off |
| 28841 | count raised at world load |
| 28842 | count zeroed at OnAdded |
| 28843 | errors |

The slots were picked by hand above every reservation: `tools/registry.ts` has no free contributor block left, so they
are not in `registry-reservations.json` and may need renumbering at import.

## Proof status

Not run in game. Offline: Roslyn build, refs-resolve-check, fix-repro-check, swap-stack-audit, queue dry-run.

Forced repro `powercellcount-force`, queue `tools/harness/queues/force-powercellcount-1222.json`. `setup` puts two power
cells into the active Sim's inventory and sets the count to 0; `trigger` runs the load step; `read`: off count 0 with 2
cells held (BROKEN, would 28840), on count 2 (FIXED, fixed 28841). The cells are destroyed afterwards. Needs Into the
Future. The OnAdded part has no forced step (it needs the opportunity and its portal); it is covered by the hook count
in `run`.
