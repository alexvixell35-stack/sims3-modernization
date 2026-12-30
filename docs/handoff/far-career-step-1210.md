# Handoff: far-Sim career step (2026-12-10, `feature/far-career-step-1210`)

Branch `feature/far-career-step-1210` off `merge/clouded-cost-1208v` @9c37a9972. Design: docs/406 §8 (taken from `design/far-rh-detach-1210` @f1717dfdf), build notes in docs/406 §8.8, ledger §788.

## PR #977 findings
- No career model in #977: its docs/355 §8.2 lists `FarWork` / `FarSchool` as not built. It guards every EA level-change entry instead (FS-8 `FhsLevel` on `PromoteIfShould` / `DemoteSim` / `XpBasedCareer.LevelUp`: the Sim is woken first). Hook A wakes a held Sim at every due alarm its description owns, work-day alarms included, so without this step an FS-16 far Sim with a job is rebuilt every work day.
- FS-16 never takes Medical or LawEnforcement Sims, elders, or teens and younger (`Ft4CareerOk`, `Ft4AgeOk`).
- #977 is already in the base (import e4e77ddca plus our FX-1 v2 `FarTake.cs`). The adapter is the only code that reads it: `FcFarSet` and `FcHeld` read the FS-16 table `sFt4Desc`, and `FcPlayer` calls `FxDescScope`. None of his files were edited.

## Built
- `mods/ts3fixes/src/FarCareerCore.cs` is pure code: detach and reattach rules, plus a closed-form settle covering shifts, pay, performance and pending level.
- `mods/ts3fixes/src/FarCareer.cs` is the game side.
  - **L1 detach:** removes the seven work-day alarms the way `Career.Cleanup` does, minus the subclass extras. It does not call the virtual `Cleanup`.
  - **Pay:** goes through EA's `PayOwnerSim`.
  - **Performance:** written into `Career.mPerformance`.
  - **Level changes:** held as `Pending`, then applied through EA's `PromoteSim` / `DemoteSim` once the Sim exists again. This follows docs/349 C-b.
  - **Re-arm:** EA's `OnSetupWorkDayAlarms(false)`.
  - **Gates:** skips work while paused or saving. Household, selected and unknown-scope Sims are never touched.
- **Go-live:** the `UnloadDesim.cs` `PosHook` post-hook requests a pass in the next frame. The tick runs from `UdTick`, and the reset from `UdReset`.
- **Switch:** `farcareer` (`kFarCareer`), default ON. It does nothing unless `farsimt4` and `cloudedborn` are on. Setting `farcareer 0` is the kill switch: it reattaches every record.
- **Counters:** 6207-6218 (reserved `fixes-6207`).

## Tested (offline)
- `node tools/selftest/farcareer/run.ts`: 45 rule checks and 17 shape checks pass.
- `--mutate`: 18/18 mutants killed. One equivalent mutant was removed by simplifying the code.
- `--cov`: 21/21 decisions are taken both ways.
- `build-fixes.ts`: ok, refs-resolve 0 unresolved.
- `selftest-all`: see the commit.

## Build and queue
- **Build:** `game-copy/ts3fixes.package.far-career-step-1210`, sha256 fb59a30188b59ef6050c57dddf2d7fcf79dda163cea0053fd03022c2ee4d2476. It is **not yet registered in builds.json**: run `node tools/builds.ts add game-copy/ts3fixes.package.far-career-step-1210 --name ts3fixes.package.far-career-step-1210 --commit <sha>`.
- **Queue:** `tools/harness/queues/far-career-step-1210.json`, one BP job `bp-farcareer` using repro `farcareer-bp`. Native, ini and agent come from the 1208v set. It is a correctness queue with `scriptErrorsMax` 0, a kFarCareer read-back and a household-untouched check. It has **not been dry-run and not been started**.
  - The repro is the far take from `clouded-desimfar-bp`, then: detach, then 4 sim days run through the closed form by back-dating the record, then go-live by moving the camera, then the reattach and household checks.

## Left / risks
1. Register the build, then dry-run the queue: `node tools/harness/queue.ts tools/harness/queues/far-career-step-1210.json --dry-run`. Run it only after `bp-clouded-desimfar` is green.
2. Hollow risk handled (12-10 second pass): `FarCareerCheck pick` skips household, selectable and unknown-scope Sims and, with no employed far NPC, returns `farcareer: no employed far NPC (...)`, which fails the step (mustMatch) instead of a hollow PASS. Dry-run of the queue is clean; build registered; still NOT STARTED. If it fails with that line, the next step is a farnpc variant that prefers an NPC with a job (the pick cannot create jobs).
3. Both of these are [inferred]: that `PayOwnerSim` is safe with no Sim, and that there is no FS-16 re-entry when levels are applied in the frame after a rebuild (ledger §788).
4. A pending level change is lost if the game quits while the Sim is far. Story-progression promotions run on top of `Pending`.
5. Not built: L2 (stand-in `CareerLocation`), the §8.4 triggers, and the mod-path census (§8.7).
6. `docs/index.md` carries the design branch's docs/406 line plus §8.8, so a merge with `design/far-rh-detach-1210` will conflict on that one line.
