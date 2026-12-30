# RecordSkip player path: WIP (2026-12-24, branch feature/recskip-player-path-1224 from 12daa57794)

Not built, not compiled, not tested, not pushed. Design: recskip-player-path-1224.md.

## Written (by reading only)
- Writer: `RsTick` / `RsWritePlayer` (CloudedRecSkip.cs), called from `CbStep`. New native Pick op 15 (dead scan, closed,
  player flag; only after a measuring load), then the shared ops 1 and 2. Community, not active, no household, no
  player / unknown Sim; `RsObjOk` rules, no random spawns. Gated by `RsOn()` (kCloudedRecordSkip and native RecordSkip).
- Invalidation: world size + time (existing), `p <exe size> <time> <CL_IC_VERSION> <RK_VERSION>` + `e <count>`,
  tmp + rename with flush, `<list>.busy` crash marker (list deleted at the next load), no dead list = skip nothing.
- Page-in (op 16): one lot per second after the load, active lot first, live and unpaused only; reconcile runs first.
- Born conflict: a player list no longer forces picked lots to load whole (clouded.cpp, `why = 12` is harness only),
  and reconcile covers only lots that skipped in this load.
- Counters 9708 skipped, 9709 paged in, 9710 rejected; log line `recskip: player skipped= pagedin= rejected= left=`.
- Selftest case (unrun): `RkPlayerList` in clouded-test.h.

## Design errors found
1. Picked lots got `why = 12` (born off for them). "All eligible records" would have loaded every community lot whole on
   the second new game: worse than no RecordSkip. With born on, per-record skip only reaches lots born leaves loaded
   (stays-in rabbit-hole lots etc.), so expected skipped count is small and may be 0.
2. Nothing paged a skipped record in during play (only harness `pagein` and save), so objects would be missing until the
   first save. Now drained after load; total work goes up, only the load screen can get shorter.

## Not done
1. Queue (not written). Job A: new game, wait, expect `recskip: player list .* written=[1-9]`, census + save. Job B: second
   new game same world, require `recskip: player skipped=[1-9]` (else HOLLOW) and `left=0`; compare lots, objects, Sims
   with a RecordSkip=0 arm; save, reload, compare; load time both arms. Start from clouding-recskip-reconcile2 queue.
   The repro's `pick` op overwrites the player list, so the job must not call it.
2. Check the PatchCounters array size covers 9710 (reservation says int[9711]); docs/registry.md rows via the registry tool.
3. Writer / recheck selftests: only the list parser is covered. Managed side has none; mutant lines none.
4. docs/370 section, docs/index.md line, PLAN.md, fix ledger, docs/51.
5. Compile check: `using Sims3.SimIFace` + `Sims3.Gameplay` added to CloudedRecSkip.cs may make a name ambiguous.
   clouded-recskip.inl uses CL_IC_VERSION declared earlier in clouded.cpp (fine); clouded-test.h assumes RkPlayerList is visible.

## Open risks
- Player buys into / bulldozes a lot before it drains: page-in fails, save check reports the lot short (refusal per guard).
- Sim autonomy sees no objects on a not yet drained lot for some seconds. Paused game keeps them missing.
- Installed mods are not pinned in the list header (parent / child of objects could change). Bump CL_IC_VERSION when
  writer rules change.
- After a crash marker or a rejected list the list is not rewritten until the world file changes (index exists).
- Harness queues with RecordSkip=1 now also write and drain a player list in game 1 / later games unless they `pick`.
- Merge with merge/recskip-on-third-1224 gap b: it edits `RkSavePre`'s `!g_rkChecked` branch; here only its reconcile loop
  changed to `RkReconcileList()`.

## Save loads (answer, not built)
Unsafe today: a save load's script stream holds state for every saved object; a skipped record orphans it (docs/370
51.4), rows are only measured on .world files, and the save differs from the world file. Sliced save-complete (370
sec. 67, 212) and carry-save (docs/1001) already work on whole lots on save loads; per-record would add little
[inferred].
