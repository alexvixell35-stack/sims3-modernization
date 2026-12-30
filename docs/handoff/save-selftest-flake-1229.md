# Flaky native selftest (clouded-test.h:933, saveslim-test.h:216): WIP, cause not proven

Branch bugfix/save-selftest-flake-1229 from 09f280733. This commit holds diagnostics only, no fix.

## Seen (logs in the clouding-final build folder, read only)
- m-native.log: `z != INVALID_HANDLE_VALUE`, clouded-test.h:933. The test opens a page it just wrote with share mode 0.
  Error code was not logged. Inferred: something else held the file (ERROR_SHARING_VIOLATION); holder unknown.
- m-native3.log: saveslim-test.h:216. One assert with five conditions, so "temp file left behind" is not shown:
  a failed rewrite step (SlimFailed) fits as well. Which case and which step: unknown.
- The Alienware's selftest hang is a separate, test-only cause (bugfix/native-save-review-1229); it leaves these two alone.

## Shipped code, read, not measured
- saveslim.cpp SlimRewrite: MoveFileExW of the temp file over the ExportDB has no retry (SvOpen has one, 8 x 200 ms).
  A scanner holding either file without delete sharing would give "rename failed"; the save stays as the game wrote it,
  slimFails counts, and DeleteFileW(tmp) can leave ts3native-slim.tmp (next run overwrites it). SaveSlim is Enabled=0.
- Page open: ClOpenFail/ClBusy answer -8 (ask again) on a locked page. ClWriteAll (clouded.cpp:585) renames without retry.

## Added
- DIAG lines: clouded-test.h:933 (error, holder PIDs, copy jobs), saveslim-test.h:216 (case, step, Windows error).
- saveslim.cpp: g_svErr, logged when a pass fails. `selftest.exe --saveslim` runs that part alone.

## Next
1. Build, then loop selftest.exe (own TMP/TEMP) with and without CPU load until a DIAG line appears.
2. Scanner stand-in: a second process opening new files under TEMP with FILE_SHARE_READ only (ctypes CreateFileW).
3. If the holder is external: bounded retry in SlimRewrite for errors 32 and 5, logged, plus a test holding the
   ExportDB ~400 ms that fails without it (case 7, read-only target, must still fail). Test-side lock at 933: retry
   only on error 32.
4. 20+ full runs with and without load; selftest-all. Not done yet, and no selftest-all before this WIP commit.

## Second pass (WIP: fix written, NOT built, NOT run; no selftest-all)
Measuring: `node C:/ts3wt/save-selftest-flake-1229-loop.cjs plain 40 5 0` (old exe, diagnostics only) was still running
at hand-over; results in C:/ts3wt/save-selftest-flake-1229-runs/plain/results.txt (run 0: pass, 109 s, CPU 63% from other
builds). Do not build until it ends: it uses native/ts3native/out/selftest.exe. Loop args:
`label runs maxFail loadProcs [exe] [holdMs] [arg]`; holdMs starts save-selftest-flake-1229-hold.py on the run's TEMP
(checked: read-only open of files under its own folder, stops on a `stop` file).

Fix in this commit (read in code, not measured): HeldWait/MoveHeld (saveslim.cpp, 8 x 25 ms on errors 32, 33, 5) used by
ClWriteAll (tmp open and rename), the re-cloud page rename, both .pending renames and the save-slim rename; ClReadHeld for
the two load reads with no "ask again" (born manifest, page history). Test TestClHeld and the lock at clouded-test.h:933.

Read in code, the effect before the fix:
- born manifest write fails: tried twice back to back, then copy/warn path (CloudedSaveManifest.cs); at a trip the save is
  written and the player warned: those lots can come up empty (data loss possible, told).
- born manifest READ fails once at a load (ClOpen, clouded.cpp): "pages-missing", no retry; lots empty for the session.
- page/header write, ids, re-cloud rename, defer list, born mark, recskip files: safe fallback, lot stays loaded.
- .pending rename: left in place, the load takes it. bad.txt write: logged, mark lost after a restart. ledger line
  (ClFileLine): result ignored. older/retry mark: logged only.
- unreadable manifest in a prune scan or bad.txt: prune aborted, nothing deleted. page reads: -8, asked again.

Left: read results; build; loop with holdMs on old and new exe; loop with load (e.g. 8 procs); check what ts3fixes does
with ClOpen -2 and how often it asks again after -8; 20 passing runs, 10 loaded; native build + selftest-all; docs/PLAN;
register the build.

Plain loop result (old exe, no added load, others building): 24 runs, then the loop was killed (exit 255, not by itself).
2 failed, both exit 0xC0000409, neither at the two known asserts, no error code logged, holder unknown:
- run 17 (CPU 30%): monojit-test.h:2243, `_wfopen_s(cwIni, L"w")` failed (inferred: ini briefly held).
- run 22 (CPU 82%, died at 20 s): selftest.cpp:2393, `g_svOrigBackups == 0 && c.savePromoted == 2`.
Logs: runs/plain/r17.log, r22.log. Both need the error code logged; TestMonoJit/selftest.cpp sites are untouched by the fix.
So the fix alone will likely not give 20 clean runs.

## Third pass (12-29): diagnostics built and looped, no flake caught
- `flakediag.h` (test only): on failure logs error, path, Restart Manager holders, retry after 50/200/1000 ms; wraps
  MoveFileExW (armed in TestSaveWrite and TestSaveSlim), monojit ini open, clouded page lock. The blind HeldWait loop at
  the page lock is removed. TestSaveSlim's read-only case 7 prints this on every run: expected noise.
- Mechanism, measured with a reader that shares everything (ctypes): share-mode-0 open (clouded-test) and `_wfopen_s "w"`
  (monojit) get error 32; renaming a folder with an open file inside (savewrite promote) gets error 5. So an outside
  reader is enough to cause sites 1, 3, 4 (inferred: no holder seen at a real failure).
- Same temp path across runs: refuted for runs 17 and 22 (own TMP/TEMP per run, still failed).
- diag loop: 6 runs, 4 pass, 2 (run 0, 5) killed at the 600 s cap with no assert. Probably the known hang fixed on
  bugfix/native-save-review-1229 (337cb6be5, 7743852f4; inferred, not checked).
- Player side (savewrite.cpp SaveJobPromote, read): failed rename -> temp copy removed, the game's own backup step runs
  (SaveBackupHook). No save lost. The logged error can be stale when `.backup` still exists (same `||`).
- Left: merge the hang fix, loop until a flake is logged; fix the two test opens (allow sharing) and prove by loop; build
  and test the WIP product retry; selftest-all (not run).

## Fourth pass (12-29): hang fix merged, unattended diag loop
- Merged bugfix/native-save-review-1229 @885c25e085 (only PLAN.md conflicted).
- First catch, in the build's own selftest run (runs/build/build.log): TestSaveSlim rename of ts3native-slim.tmp over
  the ExportDB failed with error 5, Restart Manager saw no holder, the retry worked after 50 ms.
- Loop: `C:/ts3wt/save-selftest-flake-1229-loop.cjs diag 25 3 0` (detached; 25 runs max, stops after 3 failed runs,
  600 s cap, own TMP/TEMP). Results: C:/ts3wt/save-selftest-flake-1229-runs/diag/results.txt, full logs r<N>.log
  beside it. The pre-merge results are in runs/diag-premerge. Do not build while it runs (it uses out/selftest.exe).
- Reading results.txt: `run N code C Ss cpu P%`; code 0 passed, 3 = a rename failed once and a retry then worked,
  SIGTERM = killed at 600 s (`last:` holds the last printed lines), other codes: see the assert / DIAG lines below it.
  `DIAG <what> <path>: error E ... holders` names the holding processes; `DIAG retry after N ms: works` names the retry.
  The read-only case 7 of TestSaveSlim prints DIAG lines with all retries failing in every run: noise.
  The final line is `done diag: ...`.
- Limit of the diagnostics: the wrapper ends the run (exit 3) on the first failed try of an armed rename, so the
  product's own MoveHeld retry (saveslim.cpp) never gets a second try there. A code 3 does not show that the retry fails.
- Started 15:51 PHT 12-29 (loop node pid 11180, wrapper 29080). Runs 0 and 1 passed (213 s, 140 s; CPU 83-85%).
  Expected end about 16:55 PHT at 150 s per run; each hang adds up to 600 s.

## pagein-threads failure (bugfix/pagein-threads-flake-1229): fault of the test
- Run 6 of the diag loop (C1 652213, C5 1, C6 1) is the model in `pagein-threads-test.h` only. Its lock gave up after 1 s;
  under load the sim thread's `FCancel` was starved (inferred), returned without ending F, the reader changed the lot and the
  drop wrote the old census. The new `SlowHolder` case forces this and gave C1 + C5 + C6 before the fix (verified).
- Product: `FpoFCancel` / `FpoFirst` (CloudedFrozenPageOut.cs) are managed, on the sim thread, with no lock or timeout
  (read). No product race of this shape.
- Run 6's rename error 5 lines are TestSaveSlim case 7, printed by every run: not the trigger.
- Run 22 (SIGTERM 600 s): the run of this branch's build sat in the same span for over 9 min. Stack samples of its busy
  thread: `TestClCacheRandom` in `TestClouded`, in `ClCollect` / `ClFindLotIn` -> `ClLmRec`, EIP in ntdll (verified). The
  loops are bounded (3 x 300 x 40 steps), so slow, not hung (read); the time is the `VirtualQuery` calls (inferred, the
  comment there says the same). Not fixed. Next: time `selftest.exe --clouded`, then cut the walk's cost or the rounds.
- Full selftest on 9974a78b4: passed (rc 0, 988 s, `selftest ok`, pagein-threads ok). The "clouded cache random" span
  took 655 s (88 s to 743 s), so it alone can exceed the diag loop's 600 s cap (verified, one run, loaded machine).
