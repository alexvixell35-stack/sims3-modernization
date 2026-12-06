# Lane B re-cloud (2026-12-05): handoff

Branch `gaps/lane-b-recloud-1205` (worktree `.claude/worktrees/lane-b-recloud-1205`), off `gaps/clouded-integ-1205b` (9196a2430).
Pushed to remote `dev` only. Design + status: docs/370 §78, ledger docs/51 §674.

## Done
1. **rc1k root cause** (§78.1): `RcSeed` seeded EA's 1-based `mVisited` with `AddObject`'s 0-based slot, so every outside
   reference read the record before its token (PlantDef = neighbour plant or null). Fix: `RecloudCore.VisitedIndex`. Page-in
   line now reports `changed=` (identity compare) next to `nulled=`; the PlantDef set-back stays as a logged backstop.
   **Atlas P1 `PagedLots.Seed` has the same bug** (Atlas repo, not changed: Atlas is parked).
2. **Houseboat units, native half** (§78.2): `CloudedNative.PagedExt` icall (`ClPagedExtImpl`), native selftest asserts.
   `build.cmd out-laneb`: selftest ok.
3. **Retry throttle** (§78.3): `RcStep` and `ScStep` retries wait `RetryGapUs` (100 ms .. 1 s) instead of rerunning per frame.
   Selftest `recloud`: 25 mutations caught (3 new).

## Not done (next agent, in order)
1. **Builds + queue: DONE** (docs/370 §78.4): `native.lane-b-recloud-1205` + `ts3fixes.lane-b-recloud-1205` registered and staged;
   queue `tools/harness/queues/recloud-laneb-1205.json` (rc1k rerun + repro `recloud-ip-houseboat`), dry-run clean, NOT armed.
   Arm (from the main checkout): `node tools/harness/chain.ts start recloud-laneb-1205 --after generic-cloud-1205 .claude/worktrees/lane-b-recloud-1205:tools/harness/queues/recloud-laneb-1205.json`.
2. **Houseboat unit re-cloud, managed half** (design in §78.2): unit op (houseboat lot out, then port lot, `PagedExt(unit)` after
   each `OutWrite`), `CloudedHouseboatsCore.Candidate` gate, re-bind `World.ParentLotToHouseboat` after the houseboat lot's
   page-in (no §27 replay for page rows: verify static first). New switch default off (`kCloudedRecloudUnits`), counters from
   maintainer block 6000-6999 via `node tools/registry.ts reserve fixes ...`. Repro: IP, docked NPC-free houseboat unit,
   recloud + recloud-in + save/reload; add to the queue above; `recloud-ip-houseboat` then flips from the refusal to `recloud out` for the unit.
3. Selftest-all: 448 PASS, 0 FAIL on the build commit; the 4 earlier timeouts (autonomy-tier2, cleanup, offload3-closure, tier2-blockers) pass alone; cloudedidentity passes on f2fbc29e9 (the FAIL was from a log older than that commit).

## Risks
- The fix changes which record every outside reference names; anything that "worked" by the shift (nothing known) changes.
- Retry gap: a page-out after Sims leave happens up to 1 s later than before (not a vanilla-visible state).
