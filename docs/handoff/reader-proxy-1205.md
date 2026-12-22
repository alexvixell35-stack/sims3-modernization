# Handoff: reader proxy (docs/370 §52), 2026-12-05

Branch `gaps/reader-proxy-1205`, worktree `.claude/worktrees/reader-proxy-1205` (game-copy junction made). Merged
`gaps/holders-veh-1205`, `gaps/rh-roleskip-1205`, `gaps/f-desim-stub-1205` onto `gaps/e-classifier-1205` (conflicts taken as
unions; CloudedCore api 11 = UntaggedVenue, 12 = KeepKind/KeepPlan, 13 = reader proxy core). Stopped at the context cap.

## Done
- §52 reader table per family (static, two RE passes), `CloudedReaderProxyCore` in `CloudedCore.cs`, native `CL_PROXY = 32` kept
  by the mark, scan `--reader-proxy`, census self-test 7 checks + 4 mutants (21/21 killed). ts3fixes builds clean.
- selftest-all: 0 FAIL after fixing two merge leftovers (builds.json duplicate rows, CloudedReplay raw CreateDelegate -> Bind); rewind-smoke flaked once under load, passed on rerun.
- Native selftest: failed twice on timing asserts unrelated to clouded (`selftest.cpp:7300` SrRetry, `unseenfbc-test.h:503`)
  while game chains ran; the clouded block did not get to run. Rerun on a quiet machine before merging.

## Second pass (2026-12-05, commit 1606defa3 + queue commit)
Built (docs/370 §52.5): switches `kCloudedReaderProxy`, `kCloudedRabbitHoleHold` (default off); mark row record (flag 32 +
family bits 64/128/256 + role window bits 10..23, native `CL_PROXY_REC`); role-giver due rule (window start - 150 sim-min);
resident-vehicle home page-in from the instantiate pre-hooks; rabbit-hole job hold + rebind (`CloudedProxy.cs`); harness
`CloudedBornCheck("careers-base" / "careers")`. Builds `ts3fixes.clouded-proxy-1205` (db54a55a), `native.clouded-proxy-1205`
(5902c171, built without running selftest.exe). Queue `clouded-proxy-1205.json` (NOT ARMED), repros `clouded-proxy-sv/bp`.

## Next
1. Native selftest on a quiet machine (`native/ts3native/build.cmd`), then run the queue (SV + BP).
2. If the hold line never shows on BP: `CbLive` / born rows may not answer during world load (both [inferred]); log the
   first `CareerManager.OnLoadFixup` time vs native's born-row set.
3. BuildableShell: record `{count, [0] penthouse, min level}` + pre-hooks; map tags need the shell id (record the id too).
4. Time statue (page in before `CauseEffectService.BuildTimeStatues` or replay), TreasureChestEP10 / TraitChip / Wildflower
   records, `TubeElevator` / `HoloGraphicPlantObject` / `StereoCommunity` replays.
5. Rodney: OK for `kCloudedRabbitHoleHold`? Rabbit-hole lots page in at live start (exact), so the gain is world-load time only.

## First-pass plan (kept for reference)

1. Switch `kCloudedReaderProxy` (Instantiator, default False; `build-fixes.ts` XML; needs `kCloudedBorn`). In `CbMark`, after
   the keep block: when on and `r == kPinned`, collect the lot's pins (CldHookPin keys + OwnableHold reason); if
   `CloudedReaderProxyCore.ProxyLot(pins)` and every served family's live rule is built, clear `f.PinnedObject`, re-Decide,
   mark with `kFlagProxy` and **no** keep rows. Only lift a family whose rule below is built.
2. Resident vehicles (simplest, do first): in `UdDescHook` Inst/Off/Pos hooks, before the original, page in
   `desc.LotHome` when it is proxy-born (`CbFirst(home, "proxy home")`), any scope. Live check: the queue's NPC with a car
   drives its own car (not `GetNpcVehicle`), `TimeOfPurchase` and object id unchanged after page-in.
3. Role givers: per proxy lot, at mark, store the earliest window start/end (from `GetRoleTimes` / `RoleData.StartTime`) in a
   managed table rebuilt at born load from ... (no objects then: needs a native row field or sidecar; native rows carry only
   count/census/worth/flags; add a mark op or encode in a `k`-like row). Live: `CbScan` must-load when `Due(now, start, end,
   lead)`, lead = 150 sim-min (fill pass period 120 + margin) - check it against `RoleManagerTask` sleep math.
4. Rabbit holes: pre-hook `CareerManager.OnLoadFixup` (and school) so a job whose saved location owner id lies on a
   proxy-born lot is not dropped; page that lot in before the first reader (any job-list UI, `ScheduleCarpool`, work start
   - 3 h, any interaction on it), then rerun `Career.OnLoadFixup`. Household careers are the household-visible case: prove
   equal career level/location/alarms vs vanilla in the queue. Re-cloud must never dispose a rabbit hole with workers.
5. Shells: mark-time record `{count, [0] penthouse, min level}` + pre-hooks on the penthouse checks, camera, greeted-lot.
6. Coordinator adds: Oasis Landing time statue (page in ahead of `CauseEffectService.BuildTimeStatues` or replay
   `BuildStatue`), small §47 replays `TubeElevator`, `HoloGraphicPlantObject`, `StereoCommunity` (safe twice).
7. Build `ts3fixes.clouded-proxy-1205` with born + vacant + desim + proxy ON (read-back), register, queue
   `clouded-proxy-1205.json` from `clouded-rhskip-1205.json` (SV + BP: household Sim to work at a born rabbit-hole lot, NPC
   car on a born home, staffed venue visit, round trip equal, `scriptErrorsMax: 0`), dry-run.
