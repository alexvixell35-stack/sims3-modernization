# Handoff: lot-list-norefuse review findings (2026-12-28)

Source list: the six findings of the 6a write side review.

Done in this commit:
- 1: `DsTold` helper (DesimSave.cs), called after the Sim notice (`SbNewName`, the "saved anyway" notice). The
  new-name retry (`sSgNewName`) does not count as the next save. `DsRefuse(string)` is notices only.
- 2: `SbCopyOld` falls back to setting the old save aside; neither works: game save / town move not written
  (result 11, notice). A trip is still written: its write is not the Saves file [inferred, comment at
  `SgKeepWrite`].
- 5: held copy counts. 6: hold says nothing was saved; a trip copies `SgTripSave()`.

Open:
- Native part of 2: op 19 with lo = 1 must rename the save to the `.keep-<stamp>` name (savewrite.cpp
  `SwKeepCopy` / `SwKeepNow`, clouded-carry.inl op 19; assert in clouded-test.h). Until then op 19 ignores lo
  and copies again, so a failed copy means "not written" (safe, no overwrite).
- 3: `SgNewNameFollows` (CloudedSaveManifest.cs) needs `&& !SaveRun.Cur.sSgNewName`, with a test.
- 4: CloudedSeparateSave.cs end of the retry: `SbKeepOld(File(from), 0)`, then `(..., 1)`; then
  `SepBegin`, `SepCopy(task, true, true)`, `SbSet(m, File(from))`, `SaveOrig(true, false)`; correct the notice.
  Copy first: the retry's barrier sees no kept name after a failed copy-first and would not copy by itself.
- Steam 1.67 / EA 1.69 builds not run.
- Dead now: `DsRefuseText` (still asserted by tools/selftest/clearnpc/run.ts), `UnloadDesimCore.SaveRefuses`.
- Seen, not in the findings: `SgKeepWrite` with no new name writes over the save when `copy now` fails
  (CloudedSaveGuard.cs), and CloudedSaveManifest.cs does the same (`|| !SgNewNameFollows`).

## Set-aside step (2026-12-28, WIP, stopped at context limit)

Code written:
- Native op 19 `lo = 1`: `SwKeepAside` renames the save to `.keep-<stamp>` (no replace, same folder); no save of the name = 2.
  Asserts in clouded-test.h. Native selftest PASSED (exit 0, 2026-12-28)
  (`native/ts3native/selftest-only.cmd out-lnr`); the fail-without-fix check was not done (mutant line in savewrite.cpp).
- Managed: `SbKeepOld` moved to CloudedSaveGuard.cs, new `SbSafeOld(aside)` used by `SgKeepWrite` and the lot list write;
  neither copy nor rename: not written (11, `kSgNotSaved`). Trips and the hold never set aside (a trip's info step holds the
  working folder, not Saves: comment in clouded-test.h; where the trip's write ends up is unproven). A write with no save
  name is written as before.

Open:
- `node tools/selftest/saveguard/run.ts` has FAILs. Old cases expect "no copy, written and warned"; with a named save the
  result is now set aside or not written. A `NoName` helper covers 11 lines; left: "out: copied, warned, written",
  "older native ... copy armed", "after a copy-less write", "throwing short check", "no separate save, no copy possible",
  "list d", "list f". Check each: expected change or product bug.
- New cases `AsideCases` and the town-move lot list cases: run them, then show they fail with the fix undone.
- savebarrier, savekept, saveaudit not run (savebarrier/saveaudit compile CloudedSaveGuard.cs or the barrier: `SbKeepOld` moved).

## Selftests after the set-aside step (2026-12-28, stopped at context limit, head 6e07b6644)

- Green: saveguard (all; expectations updated in 6e07b6644), savekept, directsave, clearnpc. Native selftest exit 0 (previous agent).
- Not finished: householdexempt, settle (run stopped by this agent).
- Failing, test harness only (compile errors, extractors miss the moved or new members; inferred no product bug):
  - savebarrier: `saveoverlap.cs` lacks `kSgNotSaved`, `SbKeepOld` (moved to CloudedSaveGuard.cs). Add them to the cut in `savebarrier/run.ts`.
  - saveaudit: `keep-travel` lacks `SbSafeOld`, `SbKeepOld`, `kSgNotSaved`; add `method(...)` lines beside `SgKeepWrite` in `saveaudit/run.ts`.
- Not done: the fail-without-fix check for op 19 rename (mutant line "a set aside only copies", savewrite.cpp), SgKeepWrite, lot list write
  (saveguard `AsideCases` and the town-move lot list cases should fail with each undone; unconfirmed).
- Product gap, not fixed (breaks the rule, inferred from reading): `SgKeepWrite` with no new name to come (`!allowed`: direct SaveGame,
  world change, town move) arms op 12 with strict 0. If that armed copy fails at the write, native writes anyway: the old save is written
  over with no copy. Candidate fix: when `!allowed && !travel`, always make the copy now (`SbSafeOld`), never rely on the armed one.

## Joining with save-keep-old-1228 (@05626b99b, read only, not merged)

- Both lanes define `SwKeepAside` in savewrite.cpp with different signatures and meaning. Keep save-keep-old's: its `SwKeepCopy(nhd, t,
  travel, move=true)` rename plus per-entry fallback (`SwKeepAside(nhd)`) covers more (open file, half-written target). Drop this lane's
  `SwKeepAside(src, t)` and make op 19 `lo = 1` call `SwKeepCopy(nhd, t, false, true)`.
- Names match (`<name>.sims3.keep-<UTC>` with a suffix on collision), so one scheme.
- One copy per save: the managed `sSgCopied` mark must also be set when native's own info-step keep or set-aside already ran for this
  save, else a second copy or rename follows. One notice: this lane's `SbKeepOld` "renamed instead" notice and `KeepNotice` ("A full copy
  of your save is made first") both show after a set aside today; merge them, and make save-keep-old's "kept" notice the only one when
  its path handled the save. Unverified: the order of the two paths at run time.

## Step 1 and 2 partial (2026-12-28, stopped at context limit, WIP 3aec46135)

Code (3aec46135):
- Gap confirmed in code: a strict-off armed copy that failed was written anyway (savewrite.cpp info hook). Only a
  damaged save is armed at all (`SgKeepWrite` returns early otherwise).
- Native: not a trip, strict 0, copy -1: `SwKeepCopy(g_swNhd, t, false, true)` renames the old save (result 3), else not
  written (result -2). This lane's `SwKeepAside` is gone; `SwKeepCopy(..., move)` and op 19 now match save-keep-old.
  A trip is left alone: its write folder differs from the copied save [inferred from `SwTripSource`].
- Managed: `SgKeepWrite` reads 3 (renamed notice, counts as copied) and -2 (`kSgNotSaved`).

Tests:
- savebarrier PASS (run before the `SgRenamed` cut was added; not rerun). saveguard: no FAIL, with the new 3 / -2 cases
  for direct SaveGame and world change.
- saveaudit exit 1: `build\selftest\saveaudit\keep-travel.cs(244,1): error CS1022`. The added cuts in saveaudit/run.ts
  (kSgNotSaved, SbKeepOld, SbSafeOld, SgRenamed) likely broke the generated class (extra brace); look at that line.
- Native NOT built, NOT run (another agent's selftest.exe was running). New asserts in clouded-test.h are unproven,
  the .part-held "set aside" case most of all.

Not done: step 3 (mutant lines exist for the native fallback and both managed reads; none run), step 4
(householdexempt), a town-move test on the managed side.
Unproven: EA's write succeeding after the save folder was renamed between info step and write; which travel flag a
world change passes; a native-only backstop arm (`rk`) that ends in -2 has no managed notice.

Next command: `node tools/selftest/saveaudit/run.ts`, then `native/ts3native/selftest-only.cmd out-lnr`, then
`node tools/selftest/savebarrier/run.ts`.

## Write side tested (2026-12-28)

PASS: saveaudit, native selftest, savebarrier, householdexempt, saveguard (town-move test added).
Each undone fix fails a test: op 19 rename, native strict-off fallback (native selftest); SgKeepWrite no-write-over,
direct SaveGame / world change strict off, non-strict copy, result 3 / -2 reads, lot list write (saveguard).

Changed checks: saveaudit extractor skips braces in comments and strings; keep-travel: no SaveHook and no copy is not
written; wiring rules and one mutant marker follow the `move` argument and the fallback; native backstop with a held
file is now "not written".

Open: the native-only backstop (`rk`) ending in -2 only logs, the player is not told. The items under "Step 1 and 2
partial" marked unproven, and the two-notices / second-copy item, are unchanged. No selftest-all, gate or game run.

## Backstop notice step (2026-12-28, WIP, stopped at context limit; nothing built, nothing run)

Written, unproven:
- Point 1: native `g_swRkRes` (3 = renamed, -2 = not written, on the backstop's own arm only), read once by new op 25;
  managed `SgBackstopTell` after both `ea()` calls in `SgKeepWrite`; assert in clouded-test.h.
- Check that op 25 is not taken by another lane (20-22 and 24 are used here).

Next, in order:
1. saveguard stub `CloudedIc.Carry`: handle op 25 (before the `Order.Add`), add cases for 3 and -2 that fail without
   `SgBackstopTell`. saveaudit/run.ts: add a `method(...)` cut for `SgBackstopTell` beside `SgKeepWrite` (keep-travel).
2. Blocker from the second review of f6e2941ac, confirmed by reading, NOT fixed: CloudedSaveBarrier.cs:575 and :685.
   `SbCopyOld` gives -1 with no live native (`KeepFrom` fails) and with an empty `sSgName`, so `blocked` returns 11 on
   every try (`DsTold` needs r == 0). Proposed: `blocked = copied == -1 && !travel && CbLive() && sSgName.Length > 0`;
   also never block a new-name save (`SaveRun.Cur.sSgNewName`): it overwrites nothing. savebarrier cases: no native,
   new name, empty name, each failing without the fix. The line 575 literal is also an anchor in
   householdexempt/run.ts and saveaudit/run.ts.
   Not part of this: savewrite.cpp:570/752, CloudedSaveGuard.cs:1223 and the "not written" result (designed separately).
3. Finding 3: `&& !SaveRun.Cur.sSgNewName` in `SgNewNameFollows` (CloudedSaveManifest.cs:49); test in saveguard after
   `hooked()` (needs `SepBegin`). Keep `SbNameFree`: savebarrier stubs `SgNewNameFollows`.
4. Finding 4: CloudedSeparateSave.cs, after the retry's finally: if `!saved && !SbLate()`, `SbKeepOld(File(from), 0)`,
   on -1 `(.., 1)`, on -1 again stop; else `SepBegin`, `SepSaid`, `SepCopy(task, true, true)`, `SbSet(m, File(from))`,
   `SaveOrig(true, false)`, notice says written over the previous save. SepSaveTest needs `SbKeepOld` cut in run.ts.
5. Dead code: `git grep` shows `DsRefuseText` asserted by clearnpc/run.ts:42 and `UnloadDesimCore.SaveRefuses` used by
   unloaddesim/UnloadDesimTest.cs:219,271,311. By the step's rule both stay unless those asserts go with them.
6. Compile (1.67, EA 1.69, native), then saveaudit, savebarrier, householdexempt, saveguard, native selftest.

The "double notice / second copy" item is in the save-keep-old join section, not among findings 3 and 4.

## Backstop notice tested, finding 3 done (2026-12-28, stopped at context limit)

- Done: `SgBackstopTell` covered in saveaudit (keep-travel, mutant killed) and saveguard (op 25 stub, 3 and -2). Barrier
  anchors updated in saveaudit and saveguard. Finding 3: `SgNewNameFollows` is false under `sSgNewName`, with a test.
- PASS: saveaudit (run before the finding 3 change, not rerun), saveguard 523/523, sepsave 1004, shape 41.
  Native ASI built (`build/native/ts3native.asi`); its selftest stopped on `selftest.cpp` line 537 (g0w assert, likely
  the load flake): rerun before trusting it, op 25 assert not proven.
- householdexempt was running at handoff (`build/lot-list-norefuse-1228-he.log`). savebarrier not rerun.

Next: finding 4; dead code (finding 5, stays unless its asserts go); 1.67 / EA 1.69 compile; native selftest,
savebarrier, householdexempt, saveaudit; then selftest-all, builds.json, queue, PLAN.md, gate-check.

## Finding 4 and dead code done (2026-12-28)

- Finding 4 (3fad433eb): when the new-name retry fails too, `SgKeepFirst` copies the old save, or renames it when it cannot be
  copied, then the save is written over the old name and told (`OverNotice`). Nothing is moved when EA itself refuses to save
  or when neither copy nor rename works. Tests: `NewNameFails` in SepSaveTest.cs.
- Dead code: `DsRefuseText` and `UnloadDesimCore.SaveRefuses` removed, with the source checks and mutant rows that only read them
  (clearnpc, lostsim, unloaddesim). The text helpers it called (`OnceText`, `ShortText`, `RefuseText`, ...) now have tests only.
- Native op 25, result 3 is NOT tested (-2 is). Tried: x.dat held open with FILE_SHARE_DELETE only, then `save(0, 0)` on the backstop arm; the
  assert `g_swKeepRes == 3 && op 25 == 3, then 0` failed (setup or code, not known). Taken out again; native selftest not rerun after that.
- Results: saveguard, saveaudit, lostsim, clearnpc, unloaddesim, householdexempt PASS; 1.67 and 1.69 compile. savebarrier exit 1: mutant "a new name
  blocks the save" survives, its case never reaches the `TargetGone` test (needs the lost-Sim warning path with no file of that name).
- g0w assert, selftest.cpp:537: depends on time. The 50 ms job must still run when `CallThunk` starts; a pause of more than
  50 ms between the poll and the call breaks it [inferred from the test code].
- Open: a plain save (not a kept name) whose copy failed and whose new-name write then fails is still not written, only told
  (`kSepFailed`). A player's cancel of EA's disaster question reads the same there, so a rename would be wrong without a way
  to tell them apart.
- Join: `git merge-tree` against f52d3f56a conflicts in CloudedSaveGuardCore.cs, CloudedSeparateSave.cs, SaveGuardTest.cs
  and SepSaveTest.cs.

## Last three points (2026-12-28, stopped at context limit)

- Op 25 result 3: the test setup was wrong. Windows refuses to rename a folder while a file in it is open, whatever the share mode (measured),
  and the fake game save had no folder to write into. New setup: a name too long for `.part`. NOT proven: the native selftest stops earlier, at
  selftest.cpp:2398 (`TestSaveWrite`, old save changed during the write), twice in a row; cause open, this lane did not touch that test.
  A copy without `TestSaveWrite` stopped with C0000005 before any result (`build/lot-list-norefuse-1228-native3.log`).
- savebarrier: the full run with the first version of the new case exits 1 (TargetGone mutant survived). With the final case the overlap base
  passes and that mutant and both "first save with a lost Sim is refused" mutants are caught; the full run was not repeated.
- Finding 4: 6 more mutant lines (CloudedSeparateSave.cs, CloudedSaveGuardCore.cs), not run.
- Next: find why 2398 fails, native selftest to exit 0, full savebarrier, saveguard with its mutants.

## selftest.cpp:2398 (2026-12-28, stopped for a quiet window)

- Cause [verified, reproduced on run 20 of `--savew` in a scratch build]: the test's touch opened `Meta.data` with share mode 0
  while the backup worker held it, got error 32 and ignored it. The old save never changed, so promoting the copy was right.
  Test setup bug, no save harm. `savewrite.cpp` and `selftest.cpp` are the same at e50009445^ and 490e8d6cf.
- Fix (setup only, assert unchanged): retry the open, require the write. Scratch loop: 166 passes, 0 fails.
- C0000005 at 00AB1030 [verified by address and code]: without `TestSaveWrite`, `g_saveGameOrig` keeps the game address
  `FUN_00AB1030` and `TestSaveFlush` calls it. Skipped setup, not a second fault.
- One instrumented full selftest (without the fix, extra DBG print) ended `selftest ok`, exit 0.
- Not done: `build.cmd` + full selftest on this commit (stopped part way), full savebarrier, selftest-all.
