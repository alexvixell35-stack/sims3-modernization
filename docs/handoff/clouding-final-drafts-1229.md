# Queue drafts of merge/clouding-final-1229: pins to fill

All files in `tools/harness/queues/drafts`. NOT RUN in game. Fill all once the EA 1.69 package exists.
"fill" = placeholder to replace (`<...>` or `FILL`), per job unless said. "-" = no such field.

| queue (`.json.draft`) | jobs | asi | ini (`iniBase`) | fixes (`fixesPackage`) | agent (`agentPackage`, top) | other |
|---|---|---|---|---|---|---|
| `fade-save-switch-forced-1229-ea` | 1: sv-fade-save-switch | fill | fill | fill | fill | `gateBranch` |
| `save-ceiling-forced-1229-ea` | 1: sv-save-ceiling | fill | fill | fill | fill | `gateBranch` |
| `save-same-clock-forced-1229-ea` | 1: sv-save-same-clock | fill | fill | fill | fill | `gateBranch` |
| `release-forced-repros-1229` | 1: route-save-names | fill | fill | fill | fill | `pinReason`; `gateBranch` already set |
| `save-own-release-1229` | 7: save-own-a, b, c, d, e, control, matrix | fill | fill (a, b, d, control, matrix); c, e: - | fill (same five); c, e: - | fill | `pinReason` (all 7); `ourMods` in c, e (the text says it was `false`); `gateBranch` already set |

Before the dry run:
- The first four need `agentPackage` and `fixesPackage` built from this branch (walk-* and fading ops, per their notes).
- Then rename to `../<name>.json` and run `node tools/harness/queue.ts <file> --dry-run`.

2026-12-30: `bugfix/hhnull-early-1230` @ b6f273189c is merged. The `agentPackage` and `fixesPackage` pins are still unfilled: build them from the head after the last lane.

Open self-check failures after the merge (fix before the gate):
- `waitinglocals`: `Ts3Fixes.Fixes+BHhCleanupHook::CleanupHook()` has a local `HdTown` (from `bugfix/hhnull-early-1230`): fix, or a line with a proof in `waiting-hooks.txt`.
- `oldframes`: unused allow lines `CbTask.Simulate@v0.3.5`, `@v0.3.6`, `@v0.3.7` (release side).
- `hookbodies`: `CbVenueTypeHook.UpdateHook` differs from v0.3.5, released body not kept (release side).

## Three failing selftest suites (2026-12-30)
- Fixed: waitinglocals (HdClean helper), hookbodies (UpdateHook_v037), oldframes (3 stale CbTask.Simulate lines removed).
- ts3fixes compiled for EA 1.69 and Steam. CleanupHook change not yet run in a game: needs one household-cleanup job on this build.
- Not run: suite mutants (hookbodies/run.ts, oldframes/run.ts, old-frames.ts, waiting-hook-locals.ts, waiting-hook-sleep.ts; tools unchanged, run at the fold).
- Gate hole (not changed): tools/selftest-lock.ts:181-185 picks checks by file names in the check source; waitinglocals/run.ts names no ts3fixes source it reads by readdirSync, so a change to Batch588Logic.cs does not select it.

## Merged: bugfix/quit-reload-join-1229 @ 907becc981 (2026-12-30)
- Merge commit a9aa2fc85e; 243bd4e2b7 then sets `quitsimreset` ON (the lane head had the tuning False). Queue pins above are still unfilled.
- `quitsimreset` on Steam 1.67: NOT RUN.
- Still owed: one household-cleanup load job in game on the final build (19004f0f23 changed the load path).

### Left after that merge
- NOT RUN: source mutants of `tools/selftest/hookbodies/run.ts`, `tools/selftest/oldframes/run.ts`, `tools/old-frames.ts`, `tools/waiting-hook-locals.ts`, `tools/waiting-hook-sleep.ts` (`node tools/harness/run-mutants.ts <file>`).
- `tools/harness/fix-repro-check.ts` FAILED (2), fix before the gate: `cloudedrecloudfarroute` is exempt but covered by `recloud-walk-stale-forced-fix-sv` (drop the exemption); `clouded-save-refused-sv` log_match example does not match its own pattern. Both repro rows are the same as at 49f7bceb36.
- `ts3native` selftest: run 1 failed one timing assert (`p5b-test.h:471`) with a game chain running; run 2 ok.

## Debts, 2026-12-30
- **RELEASE CONDITION: `quitsimreset` is ON in this build since 243bd4e2b7 (the lane had it OFF until proven). It is proven on EA only, for quit and reload (chain139). The Steam runs `savequit-on`, `travel-off` and `travel-on` (Alienware) must PASS before the release.**
- `fix-repro-check` fixed: `clouded-save-refused-sv` waited for `log_match: ts3fixes: ...`, the harness answers the matched text only, so the until could never pass. `cloudedrecloudfarroute` exemption dropped (repro `recloud-walk-stale-forced-fix-sv` covers it, not run in game).
- `p5b-test.h` 460 and 471: clock comparisons replaced by 3 probes with the lent job parked (`probed == 3`).
- `played-test.h:201`: the test's own `CreateFileW` with share 0 on a file it had just written; cause is another process holding it under load (inferred, not reproduced; temp dir, not the output folder). The helper now waits out a sharing violation only (5 s) and prints the error.
- NOT RUN: mutants of `hookbodies/run.ts`, `oldframes/run.ts`, `old-frames.ts`, `waiting-hook-locals.ts`, `waiting-hook-sleep.ts` (57 marker lines) and of the new P5b asserts: the selftest scope guard denies mutant runs to `ts3-lane-builder`. The merger runs `node tools/harness/run-mutants.ts <file> --check "node <check>"`.
- NOT PROVEN (P5b): the old failure was not reproduced and the 20 passes under load are not done; only one full native selftest passed with the new checks.
- OPEN: a temporary `selftest --p5b` shortcut (after `TestP4` only) died with 0xC0000005 after the P4 lines in 10 of 14 loaded runs of the old test and 3 of 5 unloaded runs of the new one. Probably missing setup from the skipped tests (inferred); a real race is not ruled out. The full selftest passes. Shortcut removed; next: repeat with `TestP4DeferStop`..`TestP5` before `TestP5b`, under `cdb` if it still dies.

## Merger run for the owed mutants, 2026-12-30
- NOT RUN: all source mutants. The guard refused the ts3-merger agent: `selftest scope guard: mutant runs are only for the ts3-merger agent on a fold/*, merge/*, master or release/* branch (this call: agent ts3-merger, branch test/ea-verify-v033-m1203); lanes run no mutants. Test only what changed.`
- Cause: `.claude/hooks/selftest-scope-guard.ts` reads the branch of the session cwd (the main checkout, on a test branch), not of the worktree the command enters. Needs a session whose cwd is this worktree, or the main checkout on master.
- Baseline check times at bb7215d794: hookbodies 52 s, oldframes 244 s, waitinglocals 154 s. All mutants one at a time: about 2 h (estimate).
- PASS at bb7215d794: native build and selftest (`build.cmd`, output `clouding-final-1229-mut-out`), `waitinglocals`, `hookbodies`, `oldframes`, `fix-repro-check`.
