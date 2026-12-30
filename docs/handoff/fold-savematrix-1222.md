# Fold savematrix port handoff (2026-12-22)

Branch `bugfix/fold-savematrix-1222` off `merge/clouding-fold-1221` 205517bc90. Not merged into the fold, not run in game, not gated, no package registered.

## Done
1. 351e9ca9d2: route-cross filter for every re-cloud op (port of 7689d3859a). One scan: the fold's `RtFeedScan` serves every op but the trigger's; `RtCrossesOp` was not ported. docs/416 §8b.
2. ef7922e466: with `cloudedrecloudroutecross` off, the trigger again refuses for a tied or situation-kept NPC near the lot.
3. Merge of `dev/bugfix/savematrix-slot4-r11-1222`: rerun11 queue, repro steps, lot-check self-test, selftest-all stamp fix. No mod code. PLAN.md is the fold's copy plus one entry.

## Checks
- `test-audit.ts --at write` and `selftest-all.ts --self-check` rc 0 after the merge.
- Compile (`build-fixes.ts`) rc 0 before commits 1 and 2; no mod code changed after that.
- recloudtrigger, desimrefs, rhcloud rc 0 on both fixes; unloaddesim and tpgate rc 0 on fix 2; householdexempt rc 0 on fix 1 only (its default run includes 139 mutations, so it was not repeated).
- Both new recloudtrigger checks were seen to fail on the old source. They are source-shape checks, not behaviour tests. New `--mutate` entries were not run.
- `lot-check.ts --self-test` ok; `test-audit.ts --at write` on the rerun11 queue rc 0.
- Not run: queue dry-run, selftest-all, gate-check, `recloud` run.ts.

## Rerun11 queue before it may run
- (a) File against file: yes. `save_lot` compares script class counts of the lot in `Repro-SaveVenue` and `Repro-SaveVenueB`, strict.
- (b) The venue lot going out is not required: `stays in: ... refused` still passes. The queue note now states the narrower claim.
- (c) OPEN: no read-back of the ts3fixes build, only the native version line and switches.
- (d) `cut by the save` is no longer required. The pending state is proven by the queue count and counters 6273/6274.
- OPEN: pins `ts3fixes.package.savematrix-slot4-1220-r9-ea169` and `ts3agent.package.savematrix-slot2-1219-ea169` were not found in the main checkout's game-copy. The r9 package also lacks fixes 1 and 2: build and register an EA package from the fold, then repin.
- OPEN: `gateBranch` still names `bugfix/savematrix-slot4-r11-1222`, and `gateWaived` says "same builds as rerun10"; both must change with a new package.
- Then `queue.ts --dry-run` and `test-audit.ts --at start`.

## Rerun10 census (HarvestPlant 6->0, HarvestPlantFrostable 14->0, total 694 of 694): unresolved
Rerun11 can separate a rename from an object loss: equal script class counts in both files = only the live names changed; fewer = objects changed class or went, and the error names what grew.
Limits: it counts classes only, so a plant replaced by another of the same class, or one that lost its growth state, looks equal. It does not tell our mod from EA; that needs the vanilla control (`Repro-SaveVenueCtl`), whose file-against-file step was not checked.

## Open in the mod
For a non-trigger op (feed, agent `recloud:`), a tied or situation-kept NPC only near the lot does not hold it even when its route crosses the lot [inferred from the code]. This is the fold's keepnear rule, kept as asked.
