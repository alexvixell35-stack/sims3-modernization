# Handoff: clouded lane B, re-cloud alarm carry (2026-12-09, context budget reached)

Study: `docs/clouded-mutations-objtime.md` (temp name). Branch `feature/clouded-mutation-catchup-objtime-1209`, now rebased onto
dev `merge/clouded-cost-1208` @ 736211c29. The only conflict was in builds.json (both sides appended; both kept). The rebased tree
compiles and `tools/selftest/cloudedalarmcarry` passes. `kCloudedAlarmCarry` stays default off. The worktree
`../s3m-mut-objtime` is kept with no game-copy junction: recreate it before building and unlink it after (`[IO.Directory]::Delete(p, $false)`).

Decided by the coordinator (12-09): alarm loss at re-cloud is save-visible damage, so it is an exactness defect, not a catch-up nicety.

## Step 1: done

Rebased; tip in the report.

## Step 2: open (EA runnable queue)

1. Try `git cherry-pick <carry commit>` onto dev `ea/clouded-1208l`. If it does not apply cleanly, port it on `bugfix/ea-alarmcarry-1209` off
   `ea/clouded-1208l` in a new worktree `../s3m-ea-alarmcarry` (cleanup gate first). The touched files are `CloudedAlarmCarry*.cs` (new),
   `CloudedRecloud.cs` (AcCapture before `RcSlice sl = new RcSlice();`, AcApply before `CxRecloud` in RcFinish, AcWorldReset at world
   load and quit), `CloudedBorn.cs` (op `catchuprecloud`), `CloudedCatchUp.cs` (op `catchupcarry`), `Instantiator.cs` and the
   `build-fixes.ts` TUNING_XML, the selftest, and `householdexempt/sites.json` (2 rows).
2. EA build: `C:\Users\user\tools\msvc-dl\ea-build.bat` (never clang-cl), on the clouded-1208l-ea169-sp ts3fixes sources plus
   the carry only. Register the set `clouded-1208l-ea169-sp-ac`: the asi and agent of clouded-1208l-ea169-sp, that ts3fixes, and an ini
   copy (carry ON for the test only; it is a ts3fixes tunable, so use the `--on ...,kCloudedAlarmCarry` package variant, or the
   set's ini mechanism if the EA set switches tunables there).
3. Repin `tools/harness/queues/clouded-alarmcarry-store-1209-ea.json` to that set. Bar = EXACTNESS only, with matching regexCases:
   - Per lot, the out `captured=N` equals the in `restored=N` (no skip). The current in line also prints `startup=`. If a startup
     re-arm should count as back, require `captured == restored + startup`; this needs a per-lot `back=` field in the in line
     (`AcApply`: back = restored + startup) and the regex `back=(\d+)` equal to captured. Simplest: add ` exact=1` when
     `owner-gone + target-skip + threw == 0` and back == captured, then logRequire `clouded-alarmcarry: in lot=.* exact=1` and
     logForbid `clouded-alarmcarry: in lot=.* exact=0`.
   - `owner-gone=0` (logForbid `owner-gone=[1-9]`).
   - Census and ids unchanged: logRequire the re-cloud page-in census line `recloud: in ... census=equal` and the identity diff
     with no differing ids (copy the regexes from the spawngate / pagein-cost queues, which already check both).
   - Do not judge replay timing. Remove from the repro (`clouded-alarmcarry-st`) the `Plant.EvaluatePlantGrowth` and
     `dead=0 weeds=0` requirements, or make them soft.
4. Dry-run: `TS3_MACHINE=ea-laptop TS3_LAUNCH=ea node tools/harness/queue.ts tools/harness/queues/clouded-alarmcarry-store-1209-ea.json --dry-run`,
   which must be clean. Do not start it: the coordinator chains it.

## Step 3: done (2026-12-09)

`kCloudedAlarmCarryAll` (default off, needs `kCloudedAlarmCarry`), study §2.1 / §4.2, docs/370 §160. Build
`ts3fixes.clouded-alarmcarry-all-1209`; queue `clouded-alarmcarry-all-1209.json` (Steam SV, NOT ARMED, dry-run clean). The EA port
(step 2) should take the step 3 commit too once it is merged, or the merger rebuilds the EA package with both switches.

## Counts now (census v2, owner-aware)

603 sites. Re-cloud before the carry: 371 lost, 37 dropped at their fire, 64 never lost, 10 startup, 121 NeverPersisted.
`kCloudedAlarmCarry` carries 266; `kCloudedAlarmCarryAll` the other 142 (15 through helper targets, refused when the helper holds a
Sim). Step 3's 174 sites: 41 already carried by the lot capture, 67 by the new switch, 64 never lost, 1 Sim-target exempt, 0 open.
