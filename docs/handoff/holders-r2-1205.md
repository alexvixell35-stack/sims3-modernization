# Handoff: clouded holders round 2 (2026-12-05)

Branch `gaps/holders-r2-1205` (worktree `.claude/worktrees/holders-r2-1205`, game-copy junction made), base
`gaps/clouded-integ-1205` (c35d309b9). Design and table: docs/370 §63 and §63.1 (round 2b). Not merged, not armed, not run.

## Round 1 (done)
- Piano / HorseJump scan rules, `kCloudedFutureReplays`, `kCloudedSpawnerCatchUp`, `kCloudedHorseJump` (save-load link),
  build-fixes short package name for long `--on` lists (harness-adjacent tool change on this branch).

## Round 2b (done, after Rodney's random-equal decision 2026-12-05)
- `kCloudedSpawners`: no keep any more. Vacation spawner lots are born without spawners; `CbVacationPreSpawn` (CloudedReplay.cs)
  runs EA's pre-spawn body on a born row's first page-in. `KeepObjects=1` dropped from the queue.
- `kCloudedWeatherStone` (CloudedWeatherStone.cs): EA's spawn loop with each drawn lot paged in first.
- `kCloudedShellRecord` (CloudedShell.cs): ext bit 8 `kExtPenthouse` at mark; wish + challenge penthouse checks pre-hooked, page in
  only recorded rows. Neither `gaps/lots-special-1205` nor `gaps/holders-epB-1205` had it. Count / min level not stored (no reader).
- `kCloudedSmallReplays`: DigitalFishTank / ClothingPedestal / MinorPetBirdLarge moved PIN -> RP (`CbSmallReplay`).
- TimePortal: pin kept, reason in §63 (HasTravelData is world-start only; travel return reads the portal before any page-in).
- Harness check `CloudedHolderCheck(op)` (test-only) + repros `clouded-holders-{bp,ol,ap,egypt}`; queue 4 jobs, dry-run rc 0.
  No queue.ts / harness TS change.
- Matrix regenerated: 790 of 937 (run the scan with `--atlas <boundless-atlas checkout>` from a worktree, else every lot reads
  "occupancy unknown").
- Build `ts3fixes.clouded-holdersr2-1205` re-registered (sha 1c6a80c628f4, tuning c11d6d34bddc, 18 switches, commit e450fbc8c); native unchanged (`native.clouded-integ-1205`).

## Next
1. Run the queue (correctness; read with `clouded-digest.ts --prefix clouded-holdersr2-1205`). Egypt job is the long one.
2. TimePortal: world-start page-in of the portal lot on future worlds (record `HasTravelData` at world start, replay per portal).
3. Shell record for the apartment unit lift once `gaps/holders-epB-1205` merges (its rule 15 lift makes the bit reachable).
4. docs/51 rows for the §63 / §63.1 inferences (pre-spawn alarm session, small-replay idempotence, tube portal idempotence):
   the merger assigns ids (no counters reserved here).
