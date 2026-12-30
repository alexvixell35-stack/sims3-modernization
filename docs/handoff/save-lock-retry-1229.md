# Save file locks: unread clouded list (tests a to f written; two points open)

Branch bugfix/save-lock-retry-1229. No registry, PLAN, gate, EA or ts3fixes build yet. selftest-all not run.

## Proven (selftest.exe --clouded, Steam, green; full build.cmd / selftest-all NOT run on this head)
Block "lost-lots" in clouded-test.h TestClPend. Old code = 09f280733 with the same block (CLT_OLD).

| case | old | new |
|---|---|---|
| a held, save later clock | FAIL | pass |
| b held, same clock, quit, prune, later session | FAIL | pass |
| c older save, newer list present | FAIL | pass (c2, no own list: pass on both) |
| d damaged list | FAIL | pass after the ClParse fix below |
| e ClReread, also lot with objects | not applicable | pass |
| f1 no list yet, write fails | save goes through, said, page kept | same (see Open) |
| f2 .pending held | FAIL | pass |
| longest call, all files held | 16 ms (12 calls 109 ms) | 328 ms (12 calls 406 ms) |

Fixed: a list cut mid row parsed as a shorter valid list; ClParse now needs the closing newline.
Not detected: a list cut exactly at a line end (no row count in the header).

## Rule, as now in code (clouded.cpp)
- Any use list that does not open and parse (held, damaged, no memory): -3, g_clOwed, no list written or replaced, no re-cloud,
  nothing pruned until quit, no page scan.
- A save made meanwhile writes born.<save clock>.<list clock>.owed (empty). A load of that clock follows it when it is newer
  than born.<clock>.txt, takes rows beside what the player built (exact), and falls back to .pending.
- Carry op 32 = ClReread: one try, no wait; when the list parses, the world is opened again. -3 still owed, 0 nothing owed.
- Scan-only rows are now counted when there is no list at all (returns g_clSetN).

## Taken out of bda9b36cc (no test case needs them)
.kept copies; page .retry rescue + late-write thread; earlier .pending scan; .damaged copy and -4; prune's sticky
g_clKeepAll on an unreadable list. Kept: the held-wait window cap (10 x 25 ms per 10 s).

## Open
1. f1, not asserted: first list write fails (no list yet): the next load returns 0 although L2's page and header are on
   disk. The page is kept. Cause not looked at (test setup of ClStaleScan, or ClStaleSeen refusing it). A born
   non-paged lot has no page at all: it would stay empty (not tested).
2. b control: a page no list names (L1 gen 2) is not deleted by ClPruneRun in this setup, so "page still there" does not
   show the list is what kept it. Cause not looked at.
3. ClReread with a fallback (older clock) list and an unpaged row the player built over: row dropped [inferred, not tested].
4. Mutation lines not run. The newline rule has no mutant run.
5. CloudedBorn.cs NOT updated: drop the -4 line; -3 text: "The list of clouded lots could not be opened, so those lots show
   empty for now. Their saved contents are kept. Do not build on them until this save is loaded again." CbTask: while n == -3,
   call CloudedIc.Carry(32,0,0) every 2 s and at save start; on r != -3 run CiResWorld(r > 0), CbAdvKeysLoad(r), tell once.
6. Full build.cmd (Steam), EA (build-retail.cmd via C:\ts3wt\save-lock-retry-1229-build.ps1), ts3fixes; builds.json; PLAN.
7. Damaged list: that save never re-clouds again (by the rule).

## After debacad65: points 1 and 2 done (selftest.exe --clouded and full Steam build.cmd green)
- Code (facd189b5): ClStaleLost (clouded-stale.inl). No list, or only later clocks have one, and a lot short of its page (same
  game and world, page clock and write time not after the save): -3, no list owed, nothing loaded, written over or pruned.
- The 4 failed checks were test leftovers, not the product [verified, printed]: an earlier block sets g_clBadLost
  (clouded.cpp "else if (bad && !g_clBadLost)", no world folder), so every page scan and prune bailed (b, f1 k 0); g_clOwed
  from f1 k 0 stayed set for the save of k 1. quit() in the test now clears both. The blocking born.*.pending.tmp folder is
  not the cause (ClNameTicks skips it).
- Same test block on debacad65: f1 fails (k 0 load returns 0); b passes (facd189b5 does not change what protects p3).
- Not another save's: f1 k 1 to 3 (other game, later clock, written after the save).
- Residual [inferred, not tested]: if a bad mark could not be written earlier in the same run (g_clBadLost), a later load
  scans nothing, so ClStaleLost cannot answer -3. Needs two write faults.
- Points 3 (newline in v0.3.7 writers), 4 (cut at a line end), 5 (where the 0.3 s wait happens) and 6 (EA, ts3fixes,
  builds.json, PLAN) not done.

## Points 3 to 5 done (full Steam build.cmd with selftest green; no selftest-all, no mutant run, no EA build)
- 3: every born list v0.3.7 writes ends in a newline (its one writer is ClFormat: header and each row end in one; it returns
  -1 on overflow, nothing written) [verified, read at tag v0.3.7]. A v0.3.7 literal is in the test.
- 4: header is now "... src=<path>\0 rows=<n>\n". Fewer or more lines than n = damaged. No count (old list) = accepted.
  v0.3.7 reads the header as a C string, so it gets the same path and rows [verified by reading its ClParse; v0.3.7 itself
  not run]. A "# rows" second line was not used: a cut right after the header would still pass as an empty list.
  Tests that search a list with strstr must start after the NUL.
- 5: HeldWait (saveslim.cpp:33, added by this branch): 25 ms x 8 per call, at most 10 sleeps per 10 s over all callers.
  The measured 0.3 s is the load: ClOpenImpl (ClIcOpen, sim thread at world load; ClHistRead also from ClTripLoaded)
  through ClReadHeld, clouded.cpp:894 and :3507. ClReread probes without waiting first (clouded.cpp:3431).
  Also during play on the sim thread: writes, ClWriteAll (clouded.cpp:621, :628), page rename in ClOutWriteImpl (:3076),
  and in the save ClManifestWrite (:3253); ClPendTake (:3410) at load. Not changed: the shared window cap bounds them to
  about 0.3 s per 10 s, and only while another process holds a file [inferred from the code; write paths not timed].
  ClStaleScan has its own 250 ms per scan (clouded-stale.inl:124), outside that cap.
- Left: CloudedBorn.cs (open point 5), EA build, ts3fixes, builds.json, PLAN, gate, mutants.

## Point 5 and builds done (22c519da7)
- NUL in the header: no reader stops at it. Born list contents are parsed only by native ClParse (memchr on newline, takes the
  row count after the NUL). tools/harness, the agent mod and the save tools never read a list [verified by grep of tracked files].
  Format unchanged.
- ts3fixes: CbListStep (CbTask, every 2 s) and CbListRetry (start of the save barrier) ask op 32; on an answer other than -3:
  CiResWorld, CbAdvKeysLoad, one notice if lots came back. World quit drops it. -4 notice gone.
- tools/selftest/cloudedlistowed: model run plus wiring checks; 10 source mutants killed by hand. Old code fails at the first
  check (block missing).
- Not rerun after a late read [inferred harmless, not tested]: the other world-load steps that saw n=-3 (bornscript, born urns,
  venues, map tags, the born-lot counter 6008). ErrorTrap guard already counts -3 as lots out.
- Left: run results and native EA build below; merger: builds.json row for the merged release build, gate, mutants.

## Scope change (coordinator): native is fixed on bugfix/save-lock-native-1229
- This branch: managed code and tests only from 22c519da7 on. No EA native build here.
- Op 32 keeps its meaning (-3 owed, 0 nothing owed, above 0 lots back); a failed first list write can also recover by it.
- CbListNotStoredNotice (CloudedBorn.cs) has NO caller yet. When native returns the failed marker write, call it from the
  managed side that reads that result: if it is op 16 (ClSavePost), in SgManifestTell (CloudedSaveManifest.cs, told once
  after the save), not inside the frozen write. Check what SgManifestTell already says for that result to avoid two notices.
- Self-checks after the move of the save call: saveguard, savebarrier, travelhold, cloudedlistowed, bornensure,
  cloudednativeguard pass. savecomplete fails the same way at 999fa00c5 (shape "one barrier flag"). saveaudit fails: mutant
  anchor "not in a task: wall" is in no source at 999fa00c5 either. The full clouded*/born*/save* sweep was stopped unfinished.
- ts3fixes compiled for Steam and EA from 22c519da7 (before the save call moved and the notice was added): rebuild.
- Rebuilt after that: ts3fixes Steam 50e2cb814e93, EA ae1138899b06 (sha256 prefix, not registered in builds.json).

## Late read runs the load steps (CbListOpened)
In CbListOpened, once per owed list, same call as the load: SgStaleTell, CiResWorld, counter 6008, sCbBornT0 (new game),
CbAdvKeysLoad, BuWorldLoaded. Late only (EA does these itself at a load, through our hooks): CbVenueLate (CbVenuePut),
MtListLate (MapTagManager.Reset). CbListStep waits while a save is written; a save tries at its own start.
No step [read in code, not run in game]: BsWorldLoaded (new game only; a new game has no owed list), EtcWorldLoaded (-3 already
counts as lots out), GlWorldLoaded (no list), rabbit holes / proxy / home must-load / sail hooks (CbStep and events read the list
live; HsWorldLoaded's list use is a log line), UdReinstateArm, CbTombWorldStart, mark (n == 0, not on a save load),
HlArrivalWorldStart (not re-run: household homes are left to CbStep's must-load [inferred]).
No missing-grave notice found on the load path; the urn notice is save-time and only for urns parked and marked.
Risks: BuWorldLoaded and Reset run in one step during play (one hitch); not tested in game.
Tests: cloudedlistowed extended (late read once, not during a save); the new checks cannot pass on 2f69ca2ad (no CbListOpened).
Step 3 (savecomplete / saveaudit): c0523127b and bugfix/urn-save-through-1229 both carry changed versions of the two tests
with the new "one barrier flag" line [diff read, not run]: take them at the merge.
Builds (scratch, not registered): Steam ts3fixes.package sha 5393e8a2, EA 45e484d9.

## Halves joined (d8340032d)
- Native branch merged. Its op 33 is renumbered to 36: bugfix/urn-save-through-1229 uses 33, 34 and 35 in ClCarryImpl, bugfix/save-join-1228 uses 27 and 28.
- CbListSaveFailed (CloudedBorn.cs), called by SgManifestTell: res -2 / -3 arms a retry of op 36 every 2 s until it is not -1, or world quit. While the
  list is owed, -2 means the owed mark was not written: CbListNotStoredNotice replaces the manifest notice.
- Green: cloudedlistowed, bornensure (26/26 mutants), cloudednativeguard, saveguard, savebarrier.
- The urn branch's native-note references to op 33 are its own; native save-lock-native handoff text "op 33" now means op 36.
- Builds of d8340032d (scratch, not registered): Steam ts3fixes.package 47331f72390b, EA 75f4c92b23cb, Steam ts3native.asi df5832ce6932 (selftest ok on the second run; the first failed the timing assert p5b-test.h:432), EA ts3native-ea169.asi bde7d1e8dbe4 (no selftest). refs-resolve-check was skipped in the ts3fixes builds.
- Left before the release merge: rebase or merge with the release branch and urn-save-through, take the newer savecomplete / saveaudit tests, gate, mutants, builds.json, game run.

## Review fixes F1 to F5 (f81780b86..afd8c5f21)
- Rule (ClOpenImpl): own list (.txt or taken .pending), `.unwritten` record and `.owed` mark of the clock. Those not newer than the
  loaded save's `.nhd` come before newer ones, then the newest wins; ties: record, mark, list. Newer ones still count when nothing
  else is there. Files written after their save are dated with the `.nhd` time (ClSetTime), late writes too.
- A save with no born lot writes an empty list when its clock has a record.
- Residual [inferred, not tested]: a save that fails after its info step could not write its list leaves its record over the
  earlier one of the same clock; a clock step backwards (NTP) between two saves orders them wrongly.
- State at this commit: cloudedlistowed green (red on 026481030 first). Native: NOT verified.
- Left: (a) `selftest.exe --clouded` on 4a56135a8 (`C:\ts3wt\save-lock-retry-1229-go.sh <ts3native dir> save-lock-retry-1229-out\\st`,
  log `C:\ts3wt\save-lock-retry-1229-st.log`); red run of cases k, l, m on the old clouded.cpp (run started 17:29, built from
  f81780b86 tree); (b) native Steam build.cmd with selftest, ts3fixes Steam then EA, EA asi, suites cloudedlistowed,
  bornensure, saveguard, savebarrier.

## Green run and failed-save fix (2026-12-29)
- F1, F2 (k, l, m): 5 of 5 red on the old clouded.cpp, green on ec99d0103. `selftest.exe --clouded` PASS.
- A failed save of the same clock wrote over the earlier save's record or .pending, or re-dated its owed mark (cases n, o:
  5 of 5 red, then green). Now a copy `born.<clock>.unwritten.prev` is kept, put back when the save fails and read by loads.

Known issues (very rare, not fixed: Rodney cut the scope 2026-12-29; line numbers of 026481030 from a read-only review):
- Op 32 fault: g_clOwed is cleared (clouded.cpp:3500) and a fault returns -99, which CloudedBorn.cs:579-581 takes as finished.
- A successful list write clears a waiting list but not a waiting mark of the same clock (:3309); op 36 can write it later.
- One late slot; a mark has no record (:3217, :3283): two failed marks in a row lose the first.
- ClLate writes without sync (:3223), then deletes the record (:3225); it has no mutant and op 36 has no mark or -1 test.
- A failed save's record (newer) is still used for an older save when nothing else is there, with no notice.
- Clock stepping back: a loaded save's own source still wins unless another source of the same clock is dated within that
  save's few seconds, or the save file time is unknown (then the newest wins) [inferred].
- Op 36 can wait up to 250 ms per 10 s on the sim thread (saveslim.cpp:30-46); the comment at CloudedBorn.cs:569 says "no wait".
- CloudedBorn.cs:581-585 has no separate guards per late step; :516 does not repeat a load notice that Show did not take.
- clouded-test.h:583-588 still changes the .nhd time in case f1 (k, l, m use real file times).

Left for the next agent (context cap), on this head, one build at a time: full native Steam `build.cmd <out>` with selftest
(1800 s), EA native (`C:\ts3wt\save-lock-retry-1229-ea.cmd`), ts3fixes Steam then EA, suites cloudedlistowed, bornensure,
saveguard, savebarrier. `--clouded` is green; nothing else was run on the F1-F5 or failed-save code.

## Builds and suites left above: done on 7e7a9fd38 (2026-12-29)
- Native Steam `build.cmd` with selftest: "selftest ok", ts3native.asi sha256 2ab12e73d12f. EA `ts3native-ea169.asi` 24c20cf27479
  (built, no selftest).
- ts3fixes.package: Steam 50a2b4e4cf8d, EA ef70bb77feee. build-fixes skipped its refs check; `refs-resolve-check.ts` run by
  hand on both Ts3Fixes.dll: 0 unresolved, 0 ambiguous.
- cloudedlistowed, bornensure (26/26 mutants), saveguard, savebarrier (mutants 8/8, 36/36, 86/86): pass. savebarrier must be
  run from the worktree root (it reads one source by a relative path).
- Scratch builds in `C:\ts3wt\save-lock-retry-1229-out`, not registered. Not run: selftest-all, gate-check, game.
