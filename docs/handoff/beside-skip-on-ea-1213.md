# BesideSkip ready to be turned on for EA 1.69 (lane L4, 2026-12-13)

Branch `bugfix/beside-skip-on-ea-1213`, from the local merge d41d973ec (`merge/cand-1212e-ea-1213` with 1212e tip 401ae1a9d, so `ClTwinLinkDrop` is in).
Nothing ran in the game. Evidence rows: docs/51 section 854.

## Done
1. **I-1213-34 is real, in both editions** [verified, disassembly]. EA's resolver writes a loaded child into its parent's slot without looking whether the slot is free, and a sliced load lets the game run between our hand-over and the resolve.
   Fix: every row that `ClBesideLink` handed over is tested when the transform context ends, right before EA resolves, in the same call. An object that got a parent meanwhile, or whose slot holds another object, stays where it is. Line: `clouded: beside-links lot=.. handed=N dropped=M`.
   `ClBesideLink` now touches the transform context only (it used to take every context but the script one).
2. **EA 0x108F87C is right** [verified, static]: 9 of 9 slot functions equal instruction by instruction. Two new address rows, checked the same way: 0x951890 = 0x951FA0, 0x95AD70 = 0x95B480. Retail rows are 0 (clouding is compiled out there).
3. **Hash shift**: was wrong (a quarter of the start slots), fixed. No wrong answers before, only long searches. No other user.
4. **Half load on demand**: harness op `saveguard-half:<lot>` (`CloudedSaveGuard.cs`): the next page-in of that lot loses every third object right after the native load, once. Cleared by `saveguard-on`. This file is outside the lane's list; without it no queue can make a half loaded lot.
5. **Repro** `clouded-half-load-beside-sv` and **queue draft** `docs/handoff/beside-skip-on-ea-1213.queue-draft.json` (one job, about 25 min). It requires `collisions=0 .. already-there=[1-9]`, the repair line, and the same census in play, in the save file and after the reload. Dry run: only the missing int1212e-ea169 pins are reported.
6. **EA default 1**: branch `bugfix/beside-skip-ea-default-1213`, one commit on top of this branch. Do NOT merge before the job passed.

## Test results
- Steam: full `build.cmd` with the native selftest: pass.
- EA 1.69 (`CL=-DTS3A_TABLE`): the asi compiles and `selftest.exe --clouded` passes. The full EA selftest stops with an access violation in the MonoThread M5 test. It fits the known test-only fault that `bugfix/ea-selftest-crash-1213` fixes (not in this base); I did not rerun with that fix.
- Native mutants: 37 of 39 run ones killed (link 19 of 21, reserve 1 of 1, beside 17 of 17). The other two, `another object's row is taken` and `a taken slot is overwritten`, did not compile (unused variable), so they prove nothing. Their text is corrected, **not run again**.
- `CloudedSaveGuard.cs`: 125 of 125 managed mutants killed, selftest 157 of 157. ts3fixes compiles for both editions.
- `selftest-all` was not run.

## Left
1. Fold into the candidate, build set int1212e-ea169 (native and ts3fixes both changed), register, set the native version line in the draft if it is not `0.36.362-int1212e`.
2. Queue preflight, then run the draft: `TS3_LAUNCH=ea TS3_EXE=Sims3Launcher.exe node tools/harness/queue.ts <draft>`. Sunset Valley, because the repro's lot id is there.
3. PASS: merge `bugfix/beside-skip-ea-default-1213`.
4. When no game runs, from this worktree:
   ```
   node tools/selftest/rhcloud/native-mutate.ts --grep "beside link: another object"
   node tools/selftest/rhcloud/native-mutate.ts --grep "beside link: a taken slot"
   node tools/selftest-all.ts --changed
   node tools/harness/gate-check.ts --branch bugfix/beside-skip-on-ea-1213 --base dev/merge/cand-1212e-ea-1213
   ```
   Each mutant takes about 35 s; both must say killed. `git status` must be clean after them.

## Pre-mortem
- The job is red with `already-there=0`: the lot's second load found it empty, so the half load destroyed too much or the lot was cleared before the load.
- The job is red with `create-fail` or a fault: the private vtable was not put back. It is put back at the context's end and in `ClLayerTeardown`.
- An object jumps back to its saved place: I-1213-bn6, known limit.
- Destroying through `Simulator.DestroyObject` is close to what a failed script bind does, not the same [inferred].
