# fold-manifest-1222: native review findings of the clouding fold

Branch `bugfix/fold-manifest-1222` from `merge/clouding-fold-1221` @452f90531f, worktree `.claude/worktrees/fold-manifest-1222`.
**Status: items 2, 4, 5 and 3 are fixed (commits in the table), not run in game, mutants not run (waived until 12-25); item 1 is written on both sides with native tests, section "Item 1, state".**
All line numbers are `native/ts3native/clouded.cpp` at 452f90531f unless another file is named.

| Item | Finding | Status |
|---|---|---|
| 1 MAJOR | failed manifest write only logged | done on `bugfix/lot-list-norefuse-1228` (131a33372, 0767135af; selftests only, not run in game; `docs/handoff/lot-list-norefuse-1228.md`) |
| 2 MAJOR | page accepted with ctx flag 0 | **fixed in a3c6798b2f**, selftest green, not run in game |
| 3 minor | rows appended without checks | **fixed in de59e73282**, selftest green, not run in game |
| 4 minor | failed ledger read rewrites the file | **fixed in 75eb923af2**, selftest green, not run in game |
| 5 minor | nested -2 frees the running load | **fixed in 702e308b94** (same lot id only), selftest green, not run in game |

## 2. ClOutWriteImpl (start here: smallest MAJOR)
- [verified, docs/51 V-827-1 and I-827-5] EA ignores the return value of the lot write (vtable +0x28). Success is ctx+0x14: the context constructor 0x7D76F0 sets it to 1, writes AND their result into it (V-827-6), and the lot save returns `bl & [ctx+0x14]`. So gate on `ctxOk` only and **never on `r`**.
- Fix: after the `cycleOpen` check, `if (!ctxOk)` log, `DeleteFileW(g_clOut.temp)`, return -21. No row is written at that point. CloudedRecloud.cs already handles any non-zero answer except -20 / -99 with `CiReattach`, "lot untouched", and returns before the drop.
- Not read: whether the table save 0x7D6710 also updates the flag, and whether the package commit in `ClOutTear` reports an error. The page-written log line does not print the flag, so old logs cannot show that good pages have 1; add it to that line.
- Test: put the accept decision in a small pure function and cover flag 0 / 1 with a complete package.

## 1. Manifest before the save
- Confirmed: `ClSavePost` (2585) runs after `g_saveGameOrig` (savewrite.cpp:492); on -1 it only logs. The ledger line is written only after a manifest that worked (2512).
- Place for the new write: `SaveInfoHook` (savewrite.cpp, after the keep copy, when `r == 0`). It already refuses with `SW_KEEP_REFUSED` (11) before EA writes anything. This replaces the reviewer's "before g_saveGameOrig": a refusal there would skip EA's own cleanup path (docs/51 "Safety copy failed = save refused").
- Shape: a prepare step writes and flushes `born.<ticks>.pending`; `ClSavePost` renames it to `born.<ticks>.txt` on result 0 and deletes it on any other result. Ledger line and `ClPrunePages` stay after the rename: a ledger line after a failed first save would make the next load report missing pages (-2).
- `ClWriteAll` skips its own flush when the offload flush is on (`CoFlushOn`): the pending file needs a real flush.
- `ClSaveRow` changes the live row. Prepare must work on a copy; change the live rows only after success.
- `ClPrunePages` reads only `born.*.txt`: pages named only by a `.pending` file must be kept too.
- Load (`ClOpenImpl`): with no exact manifest, take a `.pending` of exactly this clock. Both can exist for one clock (two saves while paused, crash in the second). Idea [inferred, check]: the pending one belongs to the save when the save's .nhd is newer than it, because EA writes the working copy after it and CopyFileW keeps the write time.
- Who may refuse: only managed code knows whether EA ignores the result (`CloudedSaveGuardCore.Written(travel, kind)`: travel save, unstoppable town move). `SgKeepWrite` returns early when no lot needs a copy, so it does not arm native for an ordinary save: arm the manifest strictness separately, before that early return, through `ClIcCarry` (ops 12 to 14 are the existing arm, result and count; check that new op numbers are free). Not armed (older ts3fixes): write the save, as today.
- Not refusable: retry the write in `ClSavePost`, and tell the player through `SgNotice` if it still fails.
- Open: `SgKeepWrite` notes that Save As over an existing name and the Passport delete the old save before this point, so a refusal there would leave no save at all. Find out how to recognise them; until then they must be written with a warning.
- Open: when ts3fixes pushes the clock (`ClIcClock`, 3103) relative to the info step, and whether anything between the info step and `ClSavePost` changes the rows or the lots' object counts.
- Tests: the fake save in clouded-test.h (about 865 to 1000) already runs `SaveGameHook` with `SaveInfoHook`; saveguard selftest for the managed side. New counters: reserve through tools/registry.ts.

## Item 1, state (fifth agent, 2026-12-22): native and managed written, native tests added by the sixth agent
- [x] Steps 1 to 6 and the native half of step 7 (ops 15 and 16). Native selftest and `--clouded` pass, new cases below included.
- [x] Managed half of step 7: `CloudedSaveManifest.cs` (`SgManifestWrite` around `SgKeepWrite`, ops 15 and 16), saveguard cases (`ListCases`, one shape check), the text in householdexempt. The build takes new files by itself. No native change.
- [x] All cases of the **Tests** row below: `TestClPend` in clouded-test.h (through the save hooks with a fake game, `ClOpenImpl` and `ClPruneRun`), the worker-off flush in clouded-offload-test.h, `g_clOpenNhd` in the `ClWhy` case. No bug found in the new code. 26 `// mutant:` rows (clouded.cpp 22, savewrite.cpp 2, clouded-carry.inl 2): each anchor matches once, **none was run**.
- Differences from the decided text: `ClSaveInfo(nhd, travel)` holds the whole refusal test, so savewrite.cpp has one new line; op 15 takes id 1 = strict, other = not strict, and resets the result, so call it with 0 for a travel save or town move before the write (op 16 is then never an older save's answer); skip kHold; the result is also reset in `ClSavePre`; a `.pending` taken at a load adds the ledger line.
- Notice only once: `SgManifestWrite` only notes the answer, `SgManifestTell` speaks at the end of `SbRunRedo` (its old body is now `SbRunTwice`), after a second write by `CloudedCarryCore.Redo`. Second write went well = no notice; second write refused, failed or not reached = one notice.
- **Still open**: all mutant rows (waived until 12-25): the 26 native ones, CloudedSaveManifest.cs, and the savebarrier and cloudedcarry checks after the `SbRunRedo` split (their run.ts runs mutants by itself). No game run of a refused save as the player sees it (EA's own error plus our notice). travelhold/run.ts passes (17 checks, 22 shape checks). refs-resolve-check does not read TS3_REF_DIR: in a worktree without the game-copy junction give it `--game <main>/game-copy/assemblies <main>/game-copy/simler90/ref`.
- clouded-test.h 1133: local `buf` renamed to `mbuf`; the selftest did not compile at 7dfb51b7bc (C4456 with /WX).

## Item 1, decided code (third agent, 2026-12-22; read in the code, NOT written yet)
The design answers are in the main checkout, `.claude/fold-manifest-re-1222.md`; nothing read so far contradicts them. Native only, except step 7. Line numbers at 3e86b15ae9.
1. **`ClWriteAll`** (clouded.cpp 553): last parameter `bool sync = false`, `co = !sync && CoFlushOn()`. The pending file passes true.
2. **`ClNameTicks`** (473): last parameter `bool pend = false`, which also takes the 29 character `born.<16 hex>.pending`. `ClPruneRun` (672): pattern `born.*`, pend = true. `ClOpenImpl` and the test at clouded-test.h 581 keep the default.
3. **Split `ClManifestWrite`** (2531). `ClManifestPrepare()`: same rows, but `ClSaveRow` runs on the copy `row`; same "nothing to write" rule; writes `born.<ticks>.pending`. State `g_clPend`: -1 failed, 0 nothing to write, 1 written. `ClManifestWrite()` stays the commit, so its callers and tests keep working: if the state is not 1, prepare again (this is the retry); if it is still not 1, delete a `.pending` of this clock and answer -1 or 0. Otherwise `CoBeforeRewrite(txt)` when `CoFlushOn()`, rename with replace + write-through (rename failed: log, leave the `.pending`), then `ClSaveRow` on the live rows without CL_SLDEF, `ClLedger(true)`, `ClPrunePages`, the counter. Reset the state after each save.
4. **Info step** (`SaveInfoHook`, after the keep copy, before `UdInfoDir`): when r == 0, call a new `ClSaveInfo()` in clouded.cpp (needs `g_clLive` and `g_clGuid`, body in `__try`, a fault = failed; stub beside `ClSavePre` at 3981 for retail). It answers failed; then return `SW_KEEP_REFUSED` only if armed strict, not a travel save, and the folder of `g_swNhd` exists and ends with `.sims3` (`CutLast`, `EndsWithI`, as in `SwKeepCopy`).
5. **`ClSavePost`** (2615): result 0 = commit. Other result with state 1: commit when `ClStat(nhd)` works and its time is not older than the `.pending` (the 0x11 case; `nhd` is NULL for a travel save), else delete the `.pending`. The defer list stays on result 0 only. Clear the strict arm before the `!g_clLive` return.
6. **Load**: `g_clLoadNhd` can already be used up by `ClLoadedMark` (played.cpp 259), so note a second copy `g_clOpenNhd` at 1629; clear it when `ClOpenImpl` has used it and in `ClQuitImpl`. In `ClOpenImpl`, before the search for `born.*.txt`: a `.pending` of exactly `g_clTicks` with an .nhd not older than it is renamed to `.txt`, and the rest runs unchanged. Rename failed: read the `.pending` itself, with any = exact = true. Not usable: one log line, the `.txt` is used.
7. **Arm and result**: `ClCarryImpl` op 15 = arm strict for the next save (answer 1), op 16 = result: 1 or 0 no problem, -1 refused, -2 save written without its manifest. Both go beside op 14, before the `g_clCarryOn` test; no op above 14 is used in ts3fixes or in native (grep). Reset the result at the start of `SaveGameHook`. Managed: a new file `CloudedSaveManifest.cs` with `SgManifestWrite(travel, kind, ea)`, around the `SgKeepWrite` call at CloudedSaveBarrier.cs 213. It arms when `CbLive()`, kind is not kHold and `!Written(travel, kind)`; after the write it asks op 16 and calls `SgNotice` for -1 and -2. This way CloudedSaveGuard.cs is not touched. Check that the ts3fixes build takes new files, and add the file to the list in tools/selftest/saveguard/run.ts.
- **Tests**: the fake save in clouded-test.h (876 to 1010) with `g_clRoot` on a temp folder and one empty lot in the set. Block the `.pending` by making a folder with the name `born.<ticks>.pending.tmp`. Cases: strict = 11 and the old file untouched; not strict, travel, or no `.sims3` folder = written, result -2; result 0 = `.txt`, no `.pending`; result 0x11 with a new .nhd = `.txt`; result 4 = no `.pending`; load with .nhd newer / older than the `.pending`; prune keeps a page named only by a `.pending`.
- **Known limit**: rename failed, then a second save at the same clock, then a crash in it: the first save's manifest is lost. Put a `shortcut:` comment there.
- **Overlap with bugfix/fold-bindcheck-1222** (ad08da632c): it also changes `ClQuitImpl` (2716 and on), the declarations near 102 and 139, and clouded-test.h 792 to 860 and 1196. None of the functions of steps 1 to 5 are in its diff.

## 3. ClOpenImpl append (2670)
- Deferred rows can already be in `g_clSet` when the manifest is read (`g_clSetN > g_clDefN` lets them through), so duplicates and more than CL_MAX rows are possible.
- Fix: skip an id that `ClFind` already finds, and stop at CL_MAX with an error line.
- Open choice: on a duplicate, keep the deferred row or the manifest row. `ClManifestWrite` never lists a deferred lot, so a duplicate points to an earlier manifest and the deferred row looks right [inferred]. A row that does not fit leaves its lot empty without an owner: the load should report it as a failure (-2 path), not only log it.

## 4. ClFileLine (612 to 620)
- `ClReadAll` answers NULL for: file missing, sharing violation, empty file, 16 MB or more, no memory, short read. The code then writes a file with only the new line.
- Fix: write only when the read worked, the file does not exist, or it is empty; otherwise log and leave the file. Other caller: the create-seen list at 3131.
- A failed read also makes `ClLedger(false)` answer "never had born lots", so a load with an empty manifest folder stays silent. Report that case instead.
- Test: hold ledger.txt open without sharing, add a line, check that the old lines are still there.

## 5. Nested ClExportPageIn (2185)
- A nested call for another lot is already safe (`g_clReq == id` check). For the same lot, `ClPageInImpl` answers -2 and `ClDoneImpl(id, -2, 1)` clears `g_clReq` and runs `ClQtDone` / `ClImpDone` while the one-call load runs.
- Fix: extend the guard at 2180 with `rc == -2 && g_clReq == id && g_clInPageIn == id`. Do not refuse on `g_clReq` alone: a Done with -2 is also what frees a mark whose own Done never came. `g_clInPageIn` is declared at 3207 and must move up.
- The lot race test (clouded-test.h, `ClDoneImpl(0x4F3A21, -2, 1)`) still has `g_clInPageIn` set from above: set it to 0 there and add the nested case before it.

## Decided code for items 4, 5, 3 (second agent, 2026-12-22; read in the code; written as below, see the table)
Order 4, 5, 3; one commit each. Line numbers moved by about +11 in clouded.cpp after item 2.
- **4.** `ClReadAll(path, len, DWORD* err = NULL)`: err 0 when read, empty, or ERROR_FILE_NOT_FOUND / ERROR_PATH_NOT_FOUND; else the open error, or ERROR_READ_FAULT for short read, no memory, 16 MB or more. `ClFileLine` gets a `DWORD* err` out: with add and err it logs and does not write. `ClLedger` answers `has || err`: `ClManifestWrite` then writes its 0-lot manifest (safe: without it the next load takes an older manifest), and `ClOpenImpl` answers -2 with its own log text ("ledger not readable"). `ClIcSeen` stays as it is (new pair = 1). Managed Open only logs a negative answer (CloudedBorn.cs, world loaded), so -2 blocks nothing. Test with `g_clRoot` on a temp folder and ledger.txt held open with share 0.
- **5.** At the top of `ClDoneImpl`, after the slice check: `rc == -2 && g_clReq == id && g_clInPageIn == id` logs and returns -1; declare `g_clInPageIn` beside `g_clReq`. New point: a fault leaves `g_clInPageIn` set, and a later -2 for that lot would then never free `g_clReq`. So `rc == -99 && g_clInPageIn == id` must clear `g_clInPageIn` in Done. Keep the text `if (g_clReq == id) g_clReq = 0;` (a mutant line names it).
- **3.** Helper `ClSetAdd(row)`: 1 = `ClFind` has the id (the row already there stays), 2 = `g_clSetN >= CL_MAX`, 0 = added and `g_clGen++`. Use it for the append in `ClOpenImpl`; count both, one ERROR line for rows that did not fit, duplicates in the manifest-read line's own extra line. **Do not return -2 when the set is full** (this replaces the note in section 3): managed calls `CiResWorld(n > 0)`, so -2 would switch the id reserve off for the up to 512 live rows.

## Checks still to run
Item 2 ran: `node tools/selftest/bornensure/native-check.ts` (builds selftest.exe, runs --clouded), saveguard and hook-sites --check, all green. recloud: its 295 + 63 checks passed, but `recloud/run.ts` runs its own mutants by default and was cut off there by a timeout, so its source rows did not run as a set; the new row was checked on its own. **Do not start recloud/run.ts while mutation runs are waived** (it has no skip flag). The full selftest.exe did not run.
Items 4, 5, 3 ran: native-check.ts (--clouded) at each commit, saveguard and hook-sites --check on the last one, all green.
Still to run:
Native selftest-only build, clouding and save selftests, ts3fixes compile if managed code changes, hook-sites --check. No full selftest, gate, mutants or game run (task rules).

## What a load answer of -2 leads to (2026-12-22, read in the code)
Ledger not readable + empty manifest folder = -2 also for a game that never had clouded lots. It blocks no save and no load: CloudedBorn.cs 496 to 519 only passes the number on. `CiResWorld`, `CbAdvKeysLoad`, `BsWorldLoaded` and `BuWorldLoaded` treat -2 like 0. One difference, line 510: the first-visit mark runs only for n == 0, so a NEW world visited with an existing game guid is not marked in that load (fewer lots clouded later, nothing lost). A save load never asks for the mark.
