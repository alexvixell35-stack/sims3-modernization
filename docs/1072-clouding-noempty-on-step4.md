# 1072. No empty lot in a save, on top of the copy-first save (step 4)

2026-12-28, branch `bugfix/clouding-noempty-on-step4-1228` (from `bugfix/copy-first-save-1227`). Selftests and compile only, NOT RUN in game.

## Finding

The fault needs clouding on **and** `kCloudedSaveComplete=False` [verified: `ScOn` in `CloudedSaveAll.cs`, read]. EA then writes the clouded-out lots as they stand, empty. Step 4's defaults ship `kCloudedSaveComplete=True` (`tools/setup/build-fixes.ts`, pinned by the release defaults check) [verified]. v0.3.6 and v0.3.7 ship clouding off, so neither setting reaches the fault there.

## Change (ported from docs/370 §247 and §248)

- `kCloudedNoEmptyLot` (default True): clouding implies save-complete, `SaveAllCore.On(born, complete, noEmptyLot)`. Out lots are paged in before the save. A lot that will not come in takes step 4's path: full copy, one notice, save written. No new refusal.
- The bare re-cloud pick skips a lot marked damaged (IC op 22); `RcOut` would refuse it each time.
- `ClPruneRun` logs each page kept for a marked lot, at most 8 per run (`clouded: recloud prune kept marked lot=...`).

Trip, move-in, family switch and save-barrier logic are not changed (one barrier comment only).

## Tests

- `saveguard`: release settings (page-in before the save; stuck lot: copy, one notice, save written; both switches off shows the fault). The stuck case runs the real `SgWriteJudge` and `CslSaveRefuse`, cut from the source; only the urn check is stubbed.
- Native `--clouded`: the kept-page log line.
- Mutants: `CloudedSaveAll.cs` (switch ignored), `CloudedRecloud.cs` (pick skip removed, source shape check), `clouded.cpp` (log line removed).

## Pre-mortem

1. Saves take longer with `kCloudedSaveComplete=False` and clouding on: every out lot pages in. Accepted, an empty lot is worse.
2. A page-in keeps failing: copy first, save written, one notice. The lot in that save is empty; the copy and the kept page are the good sources.
3. Someone sets both switches False: the fault is back. Both ship True; the ini comment says what follows.
4. Every lot in the sample is marked: the bare pick finds none and re-cloud does nothing. That is the intent.
5. Many marked lots fill the prune log: capped at 8 lines per run.

## Static review

`git diff 64c7d9324 -- mods native` against docs/370 §247 and §248: one gate (`ScOn`) changes behaviour for saves, one skip for the pick, one log line. No new teleport, faked result or save-format change; no mod data in saves. No household exemption is needed: paging a lot in restores it for all Sims. `ScOn` is also read by the barrier's born and re-clouded page-in, so those now follow the same gate [verified by grep of `ScOn()`].
