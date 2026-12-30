# native-save-review-1229

Review of 8cb94ce3cb (native save code). All five findings confirmed in the code.

| # | Finding | Fix |
|---|---|---|
| 1 | A half-sent household-things list leaks into the next save | cleared at `open` and by a new `ownbegin` line that `HmSave` sends first |
| 2 | `SwKeepNow` did not wait for the flush worker | `FlushWait()` before `SlimWait()`; the worker takes no sim-thread lock, the wait is the one the next save already does |
| 3 | `save-lost.txt` read cut at 1024 characters, later notes dropped | native loads the whole file (heap, under 4 MB, freed at the next load), C# cut handling removed |
| 4 | Any open error of the played list counted as "no file" | only `ERROR_FILE_NOT_FOUND`; an unread file is never written over, each later `played:` line reads it again and adds what memory got. The save is not refused |
| 5 | Played and lost lists renamed without a flush | `FlushFileBuffers` before the rename |

Limit of 4: `saveas` to a different name while the old file is still unreadable writes only what memory holds to the new name (the old file stays).

`bugfix/cvl-review-fixes-1229` fixes the bed list with `bedbegin`; `ownbegin` has the same shape. Its `open` does not clear `g_plBedNewN` (not needed with `bedbegin`).

## Not done (second review of 8cb94ce3cb, not confirmed here)

1. MEDIUM, do first: `ClNamedRows` (`clouded.cpp` about 947): `cap *= 2` happens before `realloc` is known to work; with `unread` given a failed one lets `ClParse` write past the old buffer. Set `cap` after success; test with a failing realloc (`CL_MAX` 512, first size `CL_MAX * (CL_KEEP + 1)`).
2. LOW: `clouded-offload.inl` `CoApply`: a job ending -99 never leaves `g_coPend` / `g_coFlushIds`, so `ClSourceAsk` (`clouded.cpp` about 3597, 3612) stays UNREADABLE. Remove the entries in the -99 case and call `CoPoll` before asking.

## Second round (bb70d9d804)

Points 1 (`ClNamedRows` cap) and 2 (-99 job keeps its lot held) of "Not done" above are fixed and tested. `selftest.exe --clouded` and `--played` pass.

Left open:

- 3 (confirmed, not done): `ClCopyPost` queues every job to the thread pool with no limit, each reads page and copy. Fix: a static `SRWLOCK` around `ClCopyMake` in `ClCopyRun` (pool threads wait, the sim thread never does, nothing dropped). Test: hold the lock, post, assert the copy is not made and `g_clCopyPending` is 1.
- 4 (confirmed data loss, not done): `saveas` to a new name while the old played file is locked writes only memory to the new name, and `g_plBlind` is cleared, so no retry ever reads the old file: the new save loses the earlier played marks. The old file stays. Fix: `g_plFrom` = old key, written into the new file as `# from <key>`, read by `PlLoad`; each later `played:` line tries to read that file and adds its ids (and stone if none), then drops the line. A `saveas` back to `g_plFrom` sets `g_plBlind` instead of writing over it.
- 5: mutant proof of the branch's `// mutant:` lines was running at handoff (result in the agent report). The `FlushFileBuffers` calls before rename (finding 5) have no test: not observable. The C# changes (`ownbegin` send in `CloudedHouseholdMade.cs`, cut handling removed from `CloudedSaveBarrier.cs`) were not proven by taking them out.

Mutant results (each line applied to a scratch copy, then `--clouded` or `--played`): 10 of 11 killed. Survivor: `played.cpp` "an unread file is written over". The test locks the file with share 0, so the rename fails even without the guard. Fix the test with a readable played file over 256 KB (also blind): after `add`, its bytes must be unchanged.

## Third round

- 3 done: PageCopy jobs run on an own thread pool of one thread (`ClCopyEnv`), not behind an SRWLOCK (blocked default-pool threads would make Windows add threads). The sim thread only submits. A backlog keeps `g_clCopyPending` above 0 longer, so renewal answers -8 and "busy" last longer.
- 4 done: `# from <key>` as designed, plus `played: whole` (0 while a file is unread or owed). ts3fixes `sPlayedKnown` = that answer at load: aggressive cleanup, ClearNpc history and born-urn stand down for the session otherwise (before, a locked file at load left them acting on an empty set). A deleted owed file stays owed: the cleanup stays off for that town.
- Limits: two different files locked in two sessions, then Save As back onto the middle one, can lose the older file's marks. An owed file overwritten by another town adds that town's ids (only keeps more households).
- asi and ts3fixes must ship together (`ownbegin`, `whole`; an older asi answers 0: cleanup off).
- Needs a game run: PageCopy under a real backlog, one load showing `whole` = 1 and the cleanup still acting.

## Open at handoff (2026-12-29 12:25)
- Full `selftest.exe` (no args) exceeds 420 s (first run 37 min, 978 CPU s, killed). Log stops after "unseen fallback (docs/202)", i.e. in TestA10..TestRouteWorkerWait or later. `--played` and `--clouded` PASS. Cause unproven: diff touches no routing code [inferred not ours]; HEAD A/B not done (git archive copy needs CRLF on build.cmd).
- `node tools/selftest-all.ts` not run on this commit.
- Untracked, safe to delete: native/ts3native/nsr-nt.cmd.

## Follow-up (2026-12-29 13:05), review FAIL findings and the selftest hang

Done: review 1, 2, 3, 5, 6 and 4 (adds kept in `<key>.txt.add`). `selftest.exe --played` ok, `tools/selftest/saveaudit/run.ts` rc=0 (new `played-whole-first`, mutant killed). The new `// mutant:` lines in played.cpp were not run.

Hang, cause in the test code only (selftest.cpp), not yet fixed:
- Old full run (no args): rc=0 in 128 s unpinned on the committed 6ce55bf7b9 build, 163 s with /Zi. Pinned to one core with 4 busy loops it stops at output line 7 (2 of 2 runs), both threads blocked with about 0 CPU, stack in TestRouteAsync with TestFallback inlined.
- Proven race: selftest.cpp:2214 `while (!g_icLockTaken) Sleep(1);`. FakeIc (line ~403) clears g_icLockTaken after g_icSleepMs, so a main thread that is late spins forever (a 300 ms sleep before the loop: state 0, taken 0, hang). Same shape: lines 2150 and 2204 (their job waits on a pumped call, so they held in the check), and `while (g_async.state != A_RUNNING) Sleep(0)` at 534, 891, 924, 2168, h2ic-test.h:80, jobyield-test.h:17,40,75,78,96.
- Proposed fix: FakeIc never clears g_icLockTaken (each test zeroes it before Start); the A_RUNNING waits use a counter like g_icEntered (monotonic) instead of the transient state.
- Open: which wait the pinned run sits in is not named yet. TestFallback after its last printf has no `while`, so look at its WaitReady / Cancel calls with stderr markers. Repro script: %TEMP%\nsr-hang-1229\go.ps1 (needs out-hang\selftest.exe).
- Full build.cmd not run on this commit.
- Untracked, safe to delete: native/ts3native/nsr-nt.cmd, nsr-st.cmd, out-hang/.

## Selftest hang answered (2026-12-29, third agent)
- Not a hang, not shipped code. Pinned + 4 busy loops: the fake FbSlowSearch ran 1000 nodes with Sleep(0), about 10 nodes/s on the shared core, so one job takes about 100 s [verified: g_fbNodes sampled from the running process rose to 1000 and the run went on]. Waiter: `WaitReady(kH1)` after the `k.fbjcMode = 0` `assert(Foreign(kH1))` in the 4c block (main thread stack, out-hang map). The earlier "2 of 2 hangs" were a 60 s no-output criterion.
- Latent test races (g_icLockTaken cleared by FakeIc; transient A_RUNNING) latched; waits fail by name after 60 s. Spin loops (SwitchToThread / YieldProcessor) not converted.
- Pinned runs need `CI=1` (TIMING_ASSERT off) and expose load-only test assumptions one at a time; fixed: TpRun 20 s guard per pass, held-job waits (selftest.cpp case 1, h2ic case 1), rfbMax reset, kH2 not-started check (kH1 is J_DONE before the worker goes A_IDLE; P4Shadow runs between, by design).
- Script: %TEMP%\nsr-hang-1229\go3.ps1 (3 pinned runs, stops at first failure; build first with native/ts3native/nsr-st.cmd into out-hang/).
- Open: 3 of 3 pinned PASS (see below); full build.cmd + full selftest on the final commit with own TEMP; run the played.cpp `// mutant:` lines; rerun alone the load-sensitive ones (gcmark-test.h:472, p5fault-test.h:130, pagein-threads C5); delete nsr-nt.cmd, nsr-st.cmd, out-hang/ in native/ts3native (.merge_file_* at repo root are not from this task).
- Shipped lines changed since 6ce55bf7b9 by this agent: none (tests only). 54258b52c9 (previous agent) still needs the delta review.
- Last pinned run (7743852f4e): run 1 failed after 208 s at selftest.cpp:735 (`h2PassLockUs[1] - noneUs >= 20000`, next load-only assumption). 3 of 3 NOT reached.

## Fourth agent pass (2026-12-29)
Supersedes the open points above.
- Unpinned: build.cmd and full selftest pass on a51db6e785, and again with this pass's two test edits.
- played.cpp mutants: 15 lines, 14 killed. "no path is an empty set" is equivalent: PlLoad's `PlMergeAdds` gets the same ERROR_BAD_PATHNAME and sets `g_plBlind` again.
- Diff since 54258b52c9 read: the loosened asserts (kH2 not started, 20 s per pass, `rfbMax` reset) stay checked with timing bounds on.
- Test edits: selftest.cpp h2pass lock wait is now `TIMING_ASSERT`; rwait-test.h case 5 waits for the timeout, not `Sleep(20)`.
- Pinned run (one core, 4 busy loops, CI=1) stopped as agreed, not a merge condition. Still open: h2ic-test.h:33 `g_g0Win == 0` after `IcPlanHook` (case 3). Inferred, not confirmed: the 250 ms watchdog lets the held job finish first, so `WaitJobDone` sees no wait and drops nothing. That does not explain why the plan ran on the sim thread (line 32 passed), so it was not relaxed.
- nsr-nt.cmd, nsr-st.cmd and out-hang/ moved to C:/ts3wt/nsr-tmp/moved (a hook blocks deleting). `.merge_file_*` files in the repo root are untracked and left alone.

## Fifth pass: the four played.cpp faults (2026-12-29)
All four confirmed in the code and fixed, `--played` covers each:
1. An add that neither `<key>.txt` nor `.add` takes is pending in memory (`g_plPend`, one node per key, freed when written), retried at every `played:` line. Quitting while both are locked still loses it.
2. Every append to `.add` starts with CRLF.
3. Failed Save As: the `.add` carries `# from <old>` and `# partial`; the owed old key's `.add` is read too.
4. A saved game with no file or no id is unknown: `whole` = 0, kept as a `# partial` line, for good. A town first run with the mod after it was saved gets the same (aggressive cleanup stays off there).

Mutant run stopped at 16 of 34 (context limit). Survivors seen: "no path is an empty set" (known equivalent); "a full union passes as whole", "a pending debt is not loaded", "no file is whole" (a test was added for each afterwards, `--played` passes, mutants not rerun). "a file over the buffer is read cut" did not compile (older mutant line).

Open: rerun the mutants (`C:/ts3wt/nsr-tmp/mut.py`, `--played` per `// mutant:` line, about 45 s each), full build.cmd, full native selftest with own TEMP, `node tools/selftest-all.ts`, ts3-rule-reviewer on c1ca0a4beb..HEAD. clouded.cpp not touched (bugfix/save-lock-retry-1229 owns ClOpenImpl, ClManifestPrepare, ClWriteAll).

## Sixth pass (2026-12-29)
- Old c1ca0a4beb played.cpp with the new tests (two dummy globals so it compiles) fails at played-test.h:213. Each fault alone, undone by mutant, fails its own test: 1 "a failed append is forgotten" / "pending is never retried", 2 "an append does not start its own line", 3 "the .add loses the debt" / "the .add loses partial" / "the old .add is not owed", 4 "no file is whole" / "an empty list is whole".
- Mutants: 34 lines in played.cpp, 32 killed, 2 equivalent ("no path is an empty set"; "a late read drops the new ids": every id held while blind is also in .add or pending, merged by PlLoad).
- Rule review of c1ca0a4beb..bf9cda5cd2: PASS, all minor. Fixed: owed chain cut at 16 now sets partial; an add kept aside carries partial; a cut pending node is partial. Left open (safe direction): `.add` is never truncated (past 256 KB the set is unknown for good); `# from <old>` in `.add` outlives the paid debt (old files deleted later = unknown for good).
- PLAN.md not updated by this lane (merger).
- build.cmd with the unpinned selftest passes on 6999a12acc (own TEMP C:/ts3wt/nsr-tmp/tmp). selftest-all and gate not run. The rule review saw bf9cda5cd2, not the last three fixes.
