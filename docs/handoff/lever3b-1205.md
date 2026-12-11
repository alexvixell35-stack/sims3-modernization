# Handoff: clouded lever 3b, future-world holders (2026-12-05)

Branch `gaps/lever3-worldtypes-1205`, worktree `.claude/worktrees/lever3-worldtypes-1205`. Docs: docs/370 §46 (holder table), §45, §42
(merged from `gaps/f-desim-stub-1205`). Stopped at the context limit.

## Done
- Merged `gaps/f-desim-stub-1205` (UnloadDesim, `kCloudedDesimStub`).
- Code (all under `kCloudedWorldTypes`, default off, except the `Lot.MoveOut` pre-hook, which is under `cloudedborn`):
  `CloudedWorldTypesCore.cs` (`FutureRefuses(.., pickServed)`, `PickServed`, `Bucket`, `Pin(.., ceDirty)`), `CloudedWorldTypes.cs`
  (`CwtMarkStart`, `CwtRecordPick`, `PickHook` on `FutureDescendantService.BuildAvailableLotLists`, `CwtPickFallback`),
  `CloudedBorn.cs` (mark start call, live scan arg, `Lot.MoveOut` pre-hook).
- Self-check `tools/selftest/cloudedworldtypes` green, 9/9 mutations. Scan flags `--lever3b`, `--desim`; scan self-check ok.
- Offline Oasis Landing: 0+1 -> 11+2 (lever 3b) -> 12+2 (+desim).
- `node tools/setup/build-fixes.ts --on kCloudedBorn,kCloudedVacant,kCloudedWorldTypes,kCloudedDesimStub --tag clouded-lever3b-1205` compiles.

## Left
1. DONE: registered `ts3fixes.clouded-lever3b-1205` (commit 9a1818154, sha256 dfe48d5a..., read-back all four true). Stage it to
   `game-copy/ts3fixes.package.clouded-lever3b-1205` with the queue.
2. Queue `tools/harness/queues/clouded-lever3b-1205.json` from `clouded-all-gape-1205.json` job 0 (asi `clouded-p2h-1205`, ini
   `Clouded.Born=1`, `clearUserDirs`), new repro in `tools/harness/repros.json`: `load_world` Sunset Valley PlayFlow + `picker_play`
   (as `clouded-born-sv`), `portal_prepare`, `travel_future {prepare:true}` (TravelHandlers.cs:467; first arrival of a new save = born
   load of Oasis Landing), soft wait, `travel_home`, round trip check (`CloudedBornCheck` roundtrip). Require `settings on: ...
   kCloudedWorldTypes`, `kCloudedDesimStub`, `cloudedworldtypes: mark ce-dirty=False pick-hook=True`, `cloudedworldtypes: arrival
   pass=`, `cloudedworldtypes: descendant pick served=`, `cloudedborn: roundtrip listed [1-9][0-9]* equal`; forbid
   `cloudedworldtypes: .* threw`, `arrival pass state unknown`, `clouded-desim: household-touched`, `roundtrip .* differs [1-9]`,
   `scriptErrorsMax: 0`. regexCases for each; `node tools/harness/queue.ts --dry-run`.
3. Next holders (offline): Vehicle / BikeRack on NPC homes, role givers, rabbit holes (11), purchasable venues (8); time statue exact
   path (buff at the pass from the mark's statue type, `BuildStatue` at page-in).
4. Ledger: I-660-40 (cost equal between mark and pick: nothing touches a born lot in between) to docs/51 via the registry tool.

## Lever 3c (2026-12-05, second agent): done
- Bug fixed: the pick record never reached the born game (V-660-30). It now lives in the skip-list row bits (docs/370 §47). Native
  mask change in `clouded.cpp` (`CL_NATIVE_ONLY`), with a selftest row.
- Spawner lots page in before a dirty pass, so the spawner pin is gone. The time statue pin is kept, and its exact path is the
  per-object skip (`gaps/rh-roleskip-1205`). The TubeElevator / HoloGraphicPlantObject / StereoCommunity replays are designed in
  §47, and their pins are kept.
- Builds `native.clouded-lever3c-1205` + `ts3fixes.clouded-lever3c-1205` are staged in game-copy. The queue
  `clouded-lever3b-1205` (repro `clouded-lever3c-ol`) is not armed.

## Left
1. Arm `clouded-lever3b-1205` (two portal trips, ~60-120 min). On FAIL use `clouded-digest.ts` and `ts3-fail-triage`.
2. Build the StereoCommunity replay first (verified idempotent), then TubeElevator, then the HoloGraphicPlantObject WHOLE rule.
3. The docs/51 merge left the desim rows I-660-37/30 under the §951 table, with ids that clash with the §45 rows. Renumber them at
   the merge.
