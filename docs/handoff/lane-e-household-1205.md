# Lane E handoff: household plan, memory gate, NPC car (2026-12-05, second build)

Branch `gaps/lane-e-household-1205` off `gaps/clouded-integ-1205b` (9196a2430). Worktree `.claude/worktrees/lane-e-household-1205`
(game-copy junction; remove only with `node tools/harness/cleanup.ts worktrees --apply --branch gaps/lane-e-household-1205`).
Design: docs/376 §11.8 (file taken from master into this branch: add/add conflict at the merge, keep master's text plus §11.6).
Ledger docs/51 §673 (I-673-1..6).

## Built (switch `kCloudedHouseholdPlan`, default off, needs kCloudedBorn)
- Route-through and camera-eye page-in, GC-12 NPC preferred car no pin (first build, 1481f7227).
- Memory gate: native `compaction.cpp` op 7 lo `0x20000` (`CpTightOp`, before the mode gate, works with Compaction off;
  largest free block < `[Compaction] ThresholdMB` 320, Apex floor). Managed `HpTight` every 10 s; no answer = loose.
- GC-10 forget: tight gate = `RcHouseLots` skips `DreamsAndPromisesManager` subtrees, `HpWishLots` keeps wish lots that
  `Verdict` holds (near / active home). Re-cloud page-out: unpromised Object-subject wishes on the lot collected before
  `OutBegin`, `CancelDream` after the row is written (`HpWishesOn` / `HpCancelWishes`).
- GC-12 cleanup: `HpNpcCars` (once a second in the born scan): unseen non-household NPC with a clouded home and an EA
  generated car (`GeneratedOwnableForNpc`) in its inventory: car destroyed, NPC `UdFade`. Orphan generated cars (home clouded,
  no live Sim of that home, camera far) destroyed.
- Harness `Ts3Fixes.Fixes.HouseholdPlanCheck(op)`: gate tight|loose|auto, hhroute, hhcam, expect route|cam, hhhome, status.
- No counters (log lines only). The 6000-6999 block is live on master (04d92d663) with `kCounterSlots` 7000 there; this
  branch is off the integ line. If counters are wanted: merge master, `node tools/registry.ts reserve fixes 4 --by lane-e`.

## Builds
- `native.hhplan-1205` = build/native-hhplan-1205/ts3native.asi (0.36.312-hhplan), staged `game-copy/ts3native.asi.hhplan-1205`.
- `ts3fixes.hhplan-1205b` = `node tools/setup/build-fixes.ts --name ts3fixes-hhplan-1205b --on <every kClouded* except
  kCloudedRecordSkip, kCloudedKeepObjects>`, staged `game-copy/ts3fixes.package.hhplan-1205b`.

## Queue
`clouded-hhplan-1205` (repro `clouded-hhplan-sv`): mark + born game, gate loose, re-cloud venue, hhroute + expect, re-cloud
venue, hhcam + expect, hhhome, go home, gate tight, re-cloud venue, hhhome, re-cloud npccar, 120 s, status, gate auto.
Dry-run ok. NOT armed. Correctness only.

## Next
1. Opportunity offer check (I-673-5): RE `OpportunityManager` target selection (Opus, ~45 min). Objects are live-only reads
   [I]; a lot target that is clouded needs a refusal at offer time (household-facing: Rodney's open point on household rule).
2. Born-script save record (decision 3), design: `CloudedBornScript.BsSavePageIn` pages every born lot when any script state
   is held (`CbPageAll`, no filter). Record per held entry (`sBsHeld`) the lot ids its state belongs to at capture time, keep
   that set beside `sBsHeld`, and pass `CbPageAll(why, false, lot => heldLots.ContainsKey(lot.LotId))`. Needs a read of what
   `sBsHeld` objects are (world script objects vs. lot objects) before building; ~30 min + one save repro.
3. Route-around gate: Atlas route-aware lane must call `CloudedHouseholdCore.RouteAroundApplies` (Atlas parked).

## Decisions for Rodney
- Wish drop under tight memory is household-facing (approved narrow exception: far + unplanned only). Opportunities: same rule?
- NPC with a generated car is faded once unseen even if mid-errand away from the household (not within 250 m of the selected
  Sim, not on the active lot). Say if errands on community lots should finish first.
