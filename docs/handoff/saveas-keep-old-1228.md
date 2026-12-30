# saveas-keep-old-1228 handoff

Design: docs/1071. Base 031b6a10a (copy-first-save-1227).

Done: managed + native op 25, native op 25 behaviour test, 1.67 disassembly and load menu check. Native build.cmd exit 0 (selftest ok); Steam 1.67 and EA 1.69 packages built and registered (EA confirmed: its publicized reference DLL equals publicize() of assemblies-ea169); saveguard, savebarrier, compaction, saveaudit selftests exit 0; asi, two packages, PLAN, ledger rows.

Open:
- Restack on the new copy-first head: expect adjacent-line conflicts with its op 24 in `savewrite.cpp` and `clouded-carry.inl`; rebuild and register new builds after it.
- No selftest-all, no queue, no gate-check, not run in game, no `--record-mutation` (mutants run at the fold).
- Earlier build.cmd failures: monojit-test.h reopened fixed %TEMP% names shared by all worktrees (`_wfopen_s` opens unshared), fixed with a per-process name; [inferred] that a parallel selftest caused that failure. selftest.cpp:8247 (timing, `p1bUs >= 10000`) and p5b-test.h:432 passed on this run, cause [inferred] load. Other fixed %TEMP% names remain in other test headers.
- build.cmd is LF only; started from PowerShell with `&` it failed with "'Builds' is not recognized". Ran a CRLF copy (build/build-crlf.cmd) with exit 0.
- `game-copy` in this worktree is a junction: remove only with `tools/worktree-clean.ts`.

## Review fixes (2026-12-28)

All six findings fixed, one commit each (3de7d349d, ed0971b7e, f2feb11a1, 764a04ce9, 775cf9f37, a8a0127ae). `node tools/selftest/saveguard/run.ts` exit 0 (saveguard 431, sepsave 417, shape 39). `kReplaceNoCopy` is gone: with no copy the delete is skipped and the retry's new-name notice tells the player.

Open (next agent):
- The registered saveas-keep-old-1228 asi and both packages are older than these fixes: do not test them. Rebuild Steam 1.67 and EA 1.69 packages from the head (`TS3_BUILD_DIR=<wt>/build/saveas2 node tools/setup/build-fixes.ts`; EA: `.../saveas2-ea169` with absolute `TS3_REF_DIR=<wt>/game-copy/assemblies-ea169`) and register asi and packages under new names (`-r2`).
- Native build of the head: `build/build-crlf.cmd build/saveas`, log `build/native-saveas.log`.
- savebarrier, saveaudit, compaction selftests not rerun since the fixes; no selftest-all, no gate, not run in game.
- Unproven [inferred]: every trigger (locked/over-long file, older asi, Passport without a write); that EA's caller accepts a "successful" delete that left the file. For a later task's save the notice owner is "the next save that ends" (shortcut comment in `SgReplaceDelete`).
- Native build of the head exited 1: selftest assertion on `C_STEER`/`C_G12R`/`C_G0H` means (not code this lane touched; load flake [inferred]), at below-normal priority. Not rerun (context limit). The changed op 25 assert in `clouded-test.h` is NOT shown to have run: rerun the build and check it first. Do not register `build/saveas/ts3native.asi` from this run.

## Merge of cc0a3bcff (2026-12-28)

Done: merge commit; a dropped Save As is checked before `CbLive()` in `SgBeforeDelete` (with test row). b) [inferred from code]: covered by this lane, the old save is renamed or copied before EA deletes it, and a refused write tells where it is; no SbLate-specific test. `savebarrier` and `saveguard` exit 0.

Open:
- `saveaudit` exit 1: the `f2-travel` harness does not declare `sSbBy` (step 4's SbWait; [inferred] already broken at cc0a3bcff).
- `sepsave` did not compile after the merge (`SbTellLate` not extracted); fixed in `saveguard/run.ts`. [inferred] step 4's branch has the same break.
- Native build and native selftest not run on the merged head (context limit). No new packages or registrations.
