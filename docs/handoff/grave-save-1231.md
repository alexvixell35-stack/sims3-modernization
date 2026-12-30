# grave-save-1231: gravestones on a clouded lot across save and reload

Branch `test/grave-save-1231`, base `merge/clouding-final-1231` @ 0b0fabfad7. Test only, WRITTEN, NOT RUN. Not pushed.

- Repro `recloud-grave-stay-tb`: `recloud-grave-desc-tb` without `recloud-in` (and its pending wait).
- Queue `tools/harness/queues/grave-save-1231-ea.json`, pinned to `clfinal1231d-ea169`. **Repin to the set made after the fold.**
- Clouded before the save: `status left [1-9]` and `sCiUrns.Count` `^[1-9]`; queue also requires a `clouded-ids: urn out` log line.
- Urn count: `urns N` from the `deadrel` answer before the save is kept (`keep` `/regex/` path, new in `walk-target.ts`); the answer after `load_save` must say the same N, `lost 0`, `differs 0`.
- The `status left 0` requirements of the source repro are dropped (status is read back only): a save may re-cloud after the write.
- After the reload the lot is not required to be clouded again.
- Estimate: about 20 game minutes (timeout 45).
- `queue.ts --dry-run` made a `game-copy` junction and `build/` in the worktree: remove the worktree only with `tools/worktree-clean.ts`.
- Not run: game, selftest-all, mutants, gate, swap-stack-audit (does not cover repros).
