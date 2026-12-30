# Handoff: clouding work that was off, the Alienware's share (2026-12-13)

Branch `feature/clouding-off-alienware-1213` from `merge/integration-1212e-fold2` (e224fe3fc). **Stopped at the context limit. Not run in the game, no build registered, full selftest and gate-check not run.**

## Done
- **`kCloudedTravelHold` default ON** (source and package tuning). The two open gates are closed (`CloudedTravelHold.cs`):
  - Trip home (`GameStates.ReturnFromVacationWorld`, before EA changes anything): goes only after a good hold. Stuck: the household stays, EA's "the trip is off" notice, two more rounds a minute apart while the town plays on. The last round may load a deferred lot beside what stands there (`SgLastTry`). Then given up until the next request.
  - Edit another town and the way back (hook moved to `GameStates.EditWorld`, before its state is set): stuck = Edit Town stays open, its exit button and height map come back.
  - A throw in either no longer lets the trip go.
- **`kCloudedHbSailLive`, `kCloudedRecloudRouteCross` default ON** in source and tuning (Rodney's rule of 12-13). HbSailLive does nothing until the ini has `RecloudKeep=1` (Lenovo, L2).
- `NEVER_LOG` (harness) has `travel-hold: STUCK `: any job fails when a lot holds a trip.
- Checked: travelhold, saveguard, hbsail, recloudtrigger selftests, harness self-check, Steam compile. Mutants killed: 6 of 6 (hold core), 18 of 18 (hold), 114 of 114 (save guard).

## Pre-mortem of the travel hold
- All household Sims dead abroad and a lot that never loads: see "Review, second agent" below.
- `LeavingUpdate` and a routing rebuild run although Edit Town stays [verified in code]; that this is harmless is [inferred].
- EA sends the end-of-trip request again each day [verified: `Household.cs:3889`, a daily alarm; not in the future world]; a death and the social worker ask once, hence the rounds.
- The four method names on EA 1.69 are not checked: `travel-hold: SKIP` there means no hold. Require `travel-hold: hooks in` in the queue.

## Left, in this order
1. Ini rows in `native/ts3native/ts3native.ini`, not changed yet. No fault was found for any of them in the docs; the code was not reviewed again:
   - `Offload=1` (docs/395; read pool stays 0 until this passed). Detection for `NEVER_LOG`: `cloudoff: worker fault`, `cloudoff: drain timeout`, `cloudoff verify diff`, `cloudoff io flush-fail`.
   - `CloudWarm=1` with `CodeKB=14336`, `CloudWarmKB=3072`, `CloudWarmSlots=1352` (docs/396, Rodney 12-09; Steam only). Detection: `jit: fault .*CloudWarm drain`.
   - `PageInRequests=1` (docs/1008): nothing asks until Apex has PR loinyx/Sims3-ApexRadiance#215 (its lot streaming must call `ts3native_lot_pagein_request` and skip clouded lots). Leave Apex alone.
   Look for selftests that pin the old values.
2. Census from finished logs (not started): lots held per pin class, gnome lots, venues without a tag, per world, from `cloudedcensus` lines. Table to PR #3.
3. Two queues, dry-run only: one trip out and home with the hold (require `travel-hold: hooks in`, no `STUCK`), one sweep with the rest.
4. docs/51 rows for the [inferred] lines above (reserve ids with `tools/registry.ts`), fix-ledger row, docs/index.md, `docs/handoff/travel-save-hold-1213.md` sections 3 and 4 (trip home and edit town now refuse).
5. `selftest-all --changed` through `waitfor.ts` after the fold and the master merge, build and register, gate-check, final comment on PR #3.

Commands need `TS3_REF_DIR=<main checkout>/game-copy/assemblies` (the worktree has no game-copy).
PR #3: settled. The Lenovo dropped its L5 and left us the travel hold, HbSailLive, Offload, CloudWarm, PageInRequests and the pin classes (comment 7668588116). It took the code of `kCloudedRecloudRouteCross`; we only set the switch.

## Review, second agent (2026-12-13)
**Fault found and fixed.** EA's callers set `TravelUtil.PlayerMadeTravelRequest` before they ask for the trip home, and only EA's own `ReturnFromVacationWorld` clears it. After a refused trip it stayed on: every new request was greyed out ("AnotherTravelRequested", `TravelUtil.cs:1374`) and every save was refused (`Gameflow.cs:529`) [verified in the decompiled scripts]. So "until asked again" could not happen. Now cleared on giving up, on a throw and when the hold ends without a result. The notice also shows when the hold gives up, not only at the first round. Travelhold selftest ok, 22 of 22 mutants killed.

**EA's ends of a trip, when a lot does not load** (three rounds, then given up)
| End | EA asks | Afterwards |
|---|---|---|
| Last day, holiday town | each day again (daily alarm) | three rounds each day; the player can ask too |
| Last day, university | each day again (same alarm, `OneDayPassedUniversityUpdates`); the return flow asks once | as above |
| Future world | never by itself | the player asks at the portal |
| Last adult died, only children left (`GrimReaperSituation.cs:2463`) | once | the daily alarm after the last day |
| Last Sim died, player picks "go home" (`GrimReaperSituation.cs`, then `ServiceSituation.cs:784`) | once | no Sim can ask; whether the daily alarm survives an empty household is not read |
| Social worker takes the children or babies (`ServiceSituation.cs:784`, same cleanup) | once | as above [inferred: the babies' own path was not traced] |
| Last Sim sent home alone (`GameStates.cs:222`) | once | the player can ask; the Sim is then twice in `mEarlyDepartures` [inferred: harmless] |

**Way out for a dead household: not built, one question open.**
- *Keep the lot's record as out in the written file* is not possible: that is carry-save, which is off, unproven, and refuses every travel save (`CloudedCarryCore.Why`).
- *Go home without writing the holiday town* looks possible. EA exports the household before `SaveTravel` and ignores its result (`GameStates.cs:1666-1678`) [verified]. The working copy then keeps the town's older file, with the lot in it [inferred]. The price: the town's changes since that file are lost, graves and purchases there too.
- **Open, must be read in native first:** does the travel bin (`DownloadContent_StoreHouseholdContents`, `ExportLotContentsToTravelBin`) reach disk by itself, or only through the save listeners of 0xAB1030 (step 5 in docs/15, 0xAB12AF)? If through the listeners, skipping the write loses the **household** at arrival. Do not build it before that is known.
- If it holds: in `ThHomeTask`, after giving up and only when no living household Sim is left, let the trip go and make `SaveTravelHook` return 11 without EA's write.
- Today the player sees the "trip is off" notice twice, then a town without a household. Saving is refused while the lot is out. Quitting without saving keeps the old save whole.

**Not done:** "Left" items 1 to 5 above. Offload, CloudWarm and PageInRequests were not reviewed and stay off in the ini. No queue written, full selftest and gate-check not run, no build registered.

## Third agent (2026-12-13): step 1 done, stopped at its context limit
This section replaces "Left" item 1 and the last paragraph above.

**Done (7fa855b21).** `Offload=1` and `CloudWarm=1` in `native/ts3native/ts3native.ini`; CloudWarm with its decided budget (CodeKB 14336, MaxMethods 9544, CloudWarmKB 3072, CloudWarmSlots 1352). Read pool 0, `PageInRequests=0`. `NEVER_LOG` has four `cloudoff` rules and the CloudWarm drain fault, each with a self-check line. Harness self-check ok. Nothing else was run.

**Review.**
- Offload [verified in code]: every file operation in `clouded.cpp` that can meet a worker handle drains first (page-in 1950, page-out 2148, save 2307, world open 2454, quit 2557, snapshot drop 3409, rewrite 506); a worker verdict counts only while size and time of both files are unchanged. One small fault, only after a 120 s drain timeout with 512 flushes waiting: `CoPostFlush` (`clouded-offload.inl`) writes past `g_coFlushPath` / `g_coFlushIds`. Fix: flush in place when the list is still full after the drain. PLAN row, 12-15. A job that faulted leaves its lot in the pending lists: that lot only drains more often.
- CloudWarm [verified in code]: compiles only on the sim thread with a world up, 500 us a tick; a fault there ends all compiles of the session and is logged. That a queued method pointer stays valid across a world change is [inferred] (Mono does not unload the assemblies).

**Next, in this order.**
1. Two queues. The 1212e packages do not exist yet. No native code changed since 0.36.354-int1212d [from the 1212e handoff], so a lane test set is: the registered 1212d asi, this branch's ini, and a ts3fixes package built from this branch. Shell for both files: `queues/save-matrix-integration-1212d.json` (its forbid list and 50 regexCases).
   - Trip: steps of the repro `travel-roundtrip-bp`. It names a fixed town and no lot. New repro: `travel_state`, `travel_vacation` and `travel_home` must each be tried early; check in ts3agent which of them can be asked without starting the trip. Require `travel-hold: hooks in`, `travel-hold: go ` for the trip out and home.
   - Sweep: require `OK   clouded: offload Offload=1 `, `OK   mono jit cloud warm .*CloudWarmKB=3072 `, `9544 methods (MaxMethods)`, `jitwarm: queue drained: compiled [1-9]`, `cloudoff summary`. Use `OffloadVerify=1` in this job only, so that `cloudoff verify ok` is proof and not just silence.
   - After the fold: pin both to the 1212e packages.
2. docs/51 rows (reserve ids), fix-ledger row, docs/index.md, docs/395 and 396 status, `travel-save-hold-1213.md` sections 3 and 4.
3. Steam compile, queue.ts mutants again (its record is stale: queue.ts changed), `selftest-all --changed` through `waitfor.ts` after the 1212e fold and the master merge, build registration, gate-check.
4. The household that died abroad: the native question above is still open. Nothing new was read.
5. Closing comment on PR #3 only when the gate is green. EA 1.69: the four travel-hold method names are unchecked; CloudWarm is Steam only.

## Fourth agent (2026-12-13): flush fix and queue files, stopped at its context limit
This section replaces "Next" of the third agent.

**Done.**
- `CoPostFlush` (`clouded-offload.inl`): when the lists are still full after the drain, the flush runs on the calling thread and nothing is written past the lists. One log line per session, `cloudoff: flush list full after the drain`. The same path already existed for "no memory for the job"; a failed flush there is now counted too. Selftest block "the drain times out with the lists full" in `clouded-offload-test.h`: 512 flushes with the worker held, then two more, then only the page list full.
- Mutants of the fix: 11 of 11 killed (`.claude/co-mut.ts` in this worktree, not committed; record it with `gate-check --record-mutation`).
- Native version 0.36.354-offl1213. Native build and selftest green (asi sha256 3bddb2201c27693d...), output in `native/ts3native/out-offl1213` (not registered). Steam compile green, 0 unresolved, package in `build/ts3fixes.package` (not registered, tag clouding-off-alienware-1213).
- Two queue files, **NOT dry-run yet, not started**: `travel-hold-trip-1213.json` (about 30 min, repro `travel-hold-roundtrip-bp`) and `offload-cloudwarm-sweep-1213.json` (about 35 min, repro `clouded-sweep-offload-bp`). Each repro tries its commands once early; no lot is named. They pin `ts3native.asi`, `ts3native.ini` and `ts3fixes.package` `.clouding-off-alienware-1213`, and the 1212d agent package.
- The worktree now has the `game-copy` junction (unlink it first when the worktree is removed).

**Left, in this order.**
1. Copy the three files to `game-copy` under the names above and register them with `builds.ts add`, without a lineage repin. Then dry-run both queues.
2. docs/51 rows. `tools/registry.ts reserve` writes into the main checkout, which was not allowed during the game run: reserve when it is. Rows: queued method pointers of CloudWarm stay valid across a world change; `LeavingUpdate` and the routing rebuild are harmless when Edit Town stays; the four method names on EA 1.69.
3. Fix-ledger rows (native fix, trip-home fault, switches ON), docs/index.md, status lines of docs/395 and 396, `travel-save-hold-1213.md` sections 3 and 4 (trip home and Edit Town now refuse too).
4. Mutants of `queue.ts` with both self-checks (NOT started: the coordinator wants none alive until the master merge is through; the chain takes such a run for a live queue), `selftest-all --changed` through `waitfor.ts` after the two merge agents, `gate-check --record-mutation`, gate-check.
5. Closing comment on PR #3 only when the gate is green.
