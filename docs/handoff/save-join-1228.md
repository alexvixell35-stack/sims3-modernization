# save-join-1228 handoff (2026-12-28) (newest state: "Fifth pass" at the end)

Branch bugfix/save-join-1228 = save-keep-old bffbb7326 + merge of lot-list-norefuse 4cd0127b5. Stopped at the context cap.

## Done (unverified)
- savewrite.cpp: keep-old side taken; SwKeepAside is the one set-aside path (SwAsideNow wraps it). Lot-list inline rename removed.
- Rename waits for SaveBackupHook (g_swAsidePending, no backup worker then). Target without .nhd: in SaveInfoHook, 3/4 = refused.
- SaveBackupHook !bakFree: 3/4 = return 0 (not "backup worked").
- clouded.cpp ClSrcMoved repoints g_clDefSrc/g_clDefFrom after rename, copy and split move.
- Op 25 clash: keep-old keeps 25 (rename), lot-list backstop result is now op 28; managed calls updated (Carry(19, aside) -> 25/19).
- Managed: DesimSave = lot-list side; Barrier/Guard/GuardCore = both sides by hand. Selftest conflicts = lot-list side taken blindly.

## Open
1. Build native (MSVC, below normal), selftest.exe --clouded, --savekeep 1..14, full native selftest.
2. Native tests for points 2 and 3 (none written): failed package write, target without .nhd, page-in after rename,
   two renames, full disk (op 26 = 1, op 27 = .keep name). Each must fail without its change.
3. Managed selftests (saveguard, savebarrier, saveaudit, clearnpc, cloudedindex, directsave): HEAD-side test changes dropped
   in conflict hunks; reconcile. Check DvRecheck / SaveRun.Yield still compile against lot-list's DesimSave.
4. Design decision 1 (new free name, managed) not started. Until then a refused aside ends the save unwritten.
5. Merge lot-list's later managed fixes.

Design: docs/12392-save-held-file.md on docs/save-held-design-1228.

## Second pass (2026-12-28, stopped at context cap)
Restored/updated: directsave `sSgTrip` in recheck shape; cloudedindex `ClSrcSwap{}`; savebarrier `sSgTrip` accessor + `SaveSleep`;
saveaudit old lane's SwKeepNow..SwKeepCopy wiring, Yield/Back stub, TargetGone; SaveGuardTest `ReleaseSettings()` call.
Fixed: SaveOverlapTest stub aside = op 25; clouded-test.h backstop result = op 28; savewrite.cpp marker "an earlier copy counts unread".

Open:
- saveaudit: 4 savewrite mutants survive: "a renamed save is not followed by page-ins", "the old save is renamed before the package write",
  "a target without .nhd is written over unkept", "a pending rename is dropped" (no wiring rule covers them: the next step's tests).
- saveguard FAILs: "always throws: written and told, no new copy", "household / unknown scope: never refused for good, copied first",
  "out: copied, warned, written", "out: later saves do not warn again", "no scripts: told, copied, then written". Cause not looked at
  (check SaveGuardTest.cs stubs for the aside op 25 first; ReleaseSettings() is newly called).
- savebarrier: not rerun to a result after the stub fix.
- Native build FAILS: savewrite.cpp(562) C2086 redefinition of g_swAsidePending and g_swAsideOwn (two declarations from the join; drop one, rebuild).
- selftest.exe --clouded, --savekeep 1..14, full native selftest and managed compile not run.

## Third pass (2026-12-28, native, stopped at context cap)
- Native build compiles (e99e35d4b: duplicate g_swAside* and two unused locals dropped; comment op 28). Op 25 (rename) / 28
  (backstop result) match between ClCarryImpl and ts3fixes; 26 / 27 match CloudedSeparateSave [verified by reading].
- --savekeep 1..14: all exit 0 (test 7 now expects the info step refused when kept = 3, docs/12392).
- --clouded FAILS at clouded-test.h:1516 `copies() == 0 && SwKeep(false) == 0` (not looked at). The two asserts before it failed
  because the test's Save As / first-save targets were not in .sims3 folders; fixed in the test. Suspect the same or the folders
  now made under tmp [inferred].
- Full selftest.exe: never finished. Each run stopped at a timing assert, a different one each time (rwait-test.h:74,
  selftest.cpp:687, selftest.cpp:448), machine loaded. Rerun quiet.
- To look at: SwKeepAside returns 3 (refused) for a target folder not named *.sims3 and without .nhd (SwKeepCopy -1, nothing to move).
  Game save folders are *.sims3, so not reached in game [inferred].

## Fourth pass (2026-12-28, native)
- `--clouded` exit 0, `--savekeep` 1..15 exit 0 (own TEMP folder: the ts3n-cl*-test names are shared by every worktree).
- Faults of the join, fixed in savewrite.cpp: op 13 written by a save nobody armed; a copy told as a rename (the .nhd was asked, not the
  folder); an armed target without .nhd copied twice; op 19 of a name with no save gave -1 (lot-list: 2); a missing target folder without
  `.sims3` refused the save. An empty target folder makes no `.keep-*` (check in SwKeepCopy, so an armed save and op 19 / 25 skip it too).
- clouded-test.h: the fake game now runs SaveBackupHook when the target has a .nhd, as EA does (docs/12392 §3 moved the rename there).
  Its asserts are unchanged.
- savekeep 7: info step returns 11; ts3fixes acts on op 28 = -2 (SgBackstopTell, SgNotWritten, SaveHook's new name, docs/12393 on
  bugfix/save-separate-1228). Without SaveHook (direct SaveGame, world change) there is no retry: old save intact, player told.
- Open: the managed retry is not on this branch; save-separate's savewrite.cpp (op 13 id 3 / 4) merges near these edits. Mutants not run.
  When a target without .nhd is renamed, op 28 = 3 and op 26 = 1 may both be told [inferred]. Managed selftests: second pass list.

## Fifth pass (2026-12-28, stopped at the context cap)
- Managed half merged (58282ccfd). saveaudit has rules for all four surviving markers, plus SaveBackupHook, SwKeepAside, SwAsideNow and the
  op 19 "no such save" answer. On the code of this commit: saveaudit, savebarrier, saveguard, selftest.exe --clouded and --savekeep 1..15 all
  exit 0; ts3fixes compiles against 1.67 and 1.69 assemblies. clearnpc, cloudedindex, directsave not rerun.
- Two notices for one rename: confirmed by reading [verified]. Op 28 (or op 13) = 3 was told by SgBackstopTell / SgKeepWrite, then SgReplaced told
  op 26 = 1. Any backstop or armed rename did this, not only a target without .nhd; -2 with op 26 = 3 did it too. Now ts3fixes calls op 26 with
  id 1 or 3 after it told that answer, and native drops only that answer. A split save (4) and `.backup` (2) are still told as well as "not saved".
- Full native selftest: never finished on this head or before. The old run's log (save-join-1228-full.log) just stops, with no "Assertion failed"
  line; it ended with exit code 1, probably killed by a hook. That is no result, pass or fail.

Open, in this order:
1. Native mutants, none run: "a renamed save is not followed by page-ins", "the old save is renamed before the package write", "a target without
   .nhd is written over unkept", "a pending rename is dropped", "an empty target folder is kept", "a missing folder of another name refuses the
   save", "a save nobody armed answers op 13", "a copy is told as a rename", "an armed copy is made twice", "a told rename is told again",
   "a split save is dropped as told". saveaudit kills by source rule only; check is `selftest.exe --clouded` and `--savekeep 1..15`.
   Managed, new: "a rename is told twice" (CloudedSaveGuard.cs).
2. Full selftest.exe once, in the background, TEMP and TMP = C:\ts3wt\save-join-1228-tmp, registered with tools/harness/waitfor.ts. A failure
   of only selftest.cpp:448 or :687 (timing) means: rerun on a quiet machine.
3. Marker "a set aside only copies" (lost in the join): not checked.

## Merging bugfix/save-separate-1228 (@fb1b46287 looked at; that branch still changes)
- `git merge-tree` against 58282ccfd reports no text conflict. The hunks that sit close together in savewrite.cpp: the g_swRkRes line and its
  duplicate g_swAside* declaration (about 561), SwKeepNow's locals (908), SwKeep op 13 id 3 / 4 (about 960), the "name is taken" block in
  SaveInfoHook right after SwNoteNhd (about 1047, before RkSaveBackstop). In CloudedSaveGuard.cs: SgKeepWrite around ea() and op 13, where
  SgKeptTold was added; its tests: SaveGuardTest's CloudedIc stub.
- FAULT there [verified by reading, not run]: ClCarryImpl (clouded-carry.inl) passes only id 1 and 2 on to SwKeep. Op 13 id 3 and 4 arrive as 0,
  so the "must be a new folder" check is never armed, and id 4 answers the last copy result: 1 reads as "name taken". Fix in ClCarryImpl:
  let op 13 pass 3 and 4 too, with a test that goes through ClCarryImpl.

## Sixth pass (2026-12-28, stopped at the context cap)
- caae9f3f1: merge of save-separate 06bc3bd0a. One text conflict, SaveGuardTest `BackstopCases`: both sides kept.
- 102d44a9b: ClCarryImpl lets op 13 ids 0-4 through (op 12 still 0-2). Id 1 also drops a left-over id 3, and a trip never takes it (its
  folder is always there): with ids 3 / 4 working, both would have refused a normal save or a trip. `--savekeep 16` calls ClIcCarry for ids 0-4.
  Managed sends 0, 1, 3, 4 on op 13 and 0 / 1 on op 12 [verified by reading].
- f7db752ca: a town move that goes on unsaved says so before the move: the household may not arrive if the disk is still full, it is then only
  in the earlier save, load that save. Used in all three places (copy and write failed, write failed, retry failed).
- On f7db752ca: native build exit 0, `--savekeep` 1..16 exit 0, `--clouded` exit 0 (first run was cut by its 300 s limit, machine loaded; give it
  1500 s), saveguard and directsave exit 0. Started, no result when this was written: saveaudit, compile 1.67 and 1.69, savebarrier (2400 s):
  save-join-1228-mm.log beside the worktree; and savekeep 16 on a scratch copy with the old ClCarryImpl line: save-join-1228-mut.log (must fail).
- New mutants, not run: "the new-name arm and answer never reach SwKeep", "a dropped new-name arm refuses a later save", "a new-name arm refuses
  a trip", "a move without its save is told as a plain failure"; the texts of "a failed copy and write say nothing" / "... stop the town move" changed.
- Of the 11 older native mutants none has its own line changed. Four stand in SaveInfoHook, which gained the "name is taken" exit above them:
  "the old save is renamed before the package write", "a target without .nhd is written over unkept", "an armed copy is made twice", and
  through g_swArmed "a save nobody armed answers op 13". Rerun those four on this head.
- Survivor of save-separate, no case added: the `SgReplacedDone` test before the retry with the plain moving name (a save over an old name in the
  new town's Edit Town after a move; the "replaced save" notice then shows too early).

Next, one commit each (standing rule 12-27: the player's action goes on; warn, copy first, repair after). First look whether
C:\ts3wt\lot-list-norefuse-1228 already changes the line; if so take its version at the join and write no second one:
1. CloudedSaveBarrier.cs `if (move && !ThTry(kind) && !gone) return 11;`: it stops a town move. Read what ThTry protects; full copy of the target,
   notice, move goes on, repair after. Stop only if the save could not be loaded and no copy is possible; put that condition in the comment.
   savebarrier case that fails on the old line, one mutant.
2. "refused, another save is still running" (same file, about 12 lines below): prove by reading and a savebarrier case that the save queued by
   SbQueue runs afterwards under the name the player chose; fix it if it can be lost.
3. Trace to the end: the barrier's `return 11` after SbNewName(kind, noSim), the five in the write delegate near SbLate / unmade / own, and
   savewrite.cpp `ClSaveInfo(...)) return SW_KEEP_REFUSED`. One that ends with no save and no retry under a new name: same fix.
4. Join of lot-list-norefuse.

FIRST: saveaudit exit 1 on f7db752ca, "mutant anchor missing: if (CbLive()) SgWriteJudge(...) ... return SgKeepWrite": run.ts quotes the barrier's write
line, which the merge changed. Update the anchor, rerun. savekeep 16 with the old ClCarryImpl line: fails at its first assert, as wanted.

## Seventh pass (2026-12-28, stopped at the context cap)

Step 1: saveaudit anchor and stub updated (`SgNotWritten`, the blocked write). Not proven green until saveaudit has run.

Steps 3 to 5, read only, no code changed yet [all verified by reading]:
- Step 3: `ThTry` cannot return false (`ThHold` returns true on every path, a throw returns true), so
  `if (move && !ThTry(kind) && !gone) return 11;` never stops a move. Change to `if (move) ThTry(kind);`.
  SaveOverlapTest stubs `ThTry` false (`sHoldStuck`): its "two town moves" rows expect B refused and must expect B to wait
  for A and be written (fails on the old line). Mutant: put the old line back.
- Step 4: in a game task `SbQueue` returns only when the other save is over, and the same call writes under its name.
  New SaveOverlapTest row: A game save running, B game save, `Simulator.OnSleep` resumes A: B result 0 and written.
  Lost case: caller cannot yield (the break in `SbWait`) and `SbLater` did not queue it (synchronous call or queue switch
  off): line 448 and `SbOptionsRefused` only tell. Fix: move SbLater's `SbAdd` + `SbStart` into a helper and call it there
  when `kCloudedSaveQueue`, with a "written as soon as the other save is done" notice instead of `kBusyNotice`.
- Step 5: the barrier's `return 11` after `SbNewName` is fine (a new name follows). `unmade`: same, fine.
  `over` goes to `SbOver`, which queues again; its last refusal (10 min, or not in a task) has no retry: same helper.
  `SbLate()` (10 min hung owner): nothing written, no retry: same helper unless `Ignored(travel, kind)`.
  savewrite.cpp:1085 is fine: strict is armed only with `SgNewNameFollows`, and `KeepRefused` sets `sSgKeepOld`.
  The `g_swKeepStrict == 2` arm (keep only) was not traced.
- lot-list-norefuse changes none of these lines (in the barrier only the write delegate line).
- saveaudit still exits 1 at daca8d7a8: the anchor is past, now `keep-travel.cs` does not compile (no `SaveRun.sSgFresh`,
  `sSgTaken`, `SgNotWritten`): that stub (saveaudit/run.ts) lacks what the merged SgKeepWrite uses. FIRST next: add them,
  then run save-join-1228-m.sh again. Compile 1.67 / 1.69 and savebarrier have no result: run stopped.

## Eighth pass (2026-12-28, ended by a quiet window)

Committed: 84effe13c keep-travel stub, b0e4dd926 town move not stopped by ThTry, d07f5dd77 queued save for a caller that
cannot yield (`SbBusyTell`, `SbQueueLater`), 986d8eba0 new-name try after SbOver's last refusal and on a late save (`SbNewFile`).
The three fix commits are written only: never compiled, no selftest, no mutant run. saveaudit was stopped after 84 PASS
lines with no failure: no exit code.

Left, in order:
1. `node tools/selftest/saveaudit/run.ts`, savebarrier (2400 s), saveguard, directsave, compile 1.67 and 1.69
   (C:\ts3wt\save-join-1228-m.sh runs all). Likely first breaks: a harness missing a stub for `SbBusyTell` / `SbNewFile` /
   `SbLate` / `SbQueueLater`; SaveOverlapTest rows added blind ("listed under its name", "two town moves", the hung save row).
2. Run the four new `// mutant:` comments (CloudedSaveBarrier.cs); check each is killed.
3. Not covered by a row: the `SbQueueLater` move-out of SbLater is covered only by the old SbLater rows.
4. g_swKeepStrict == 2 and the join of never-refuse (next agent).

## Ninth pass (2026-12-28, git and reading only; nothing compiled or run)

Merged 002994042 (bugfix/lostlist-write-1228) at eaeb4fa07, no conflicts.

Three world-file hashes per game save [verified by reading]: `ClSavedMark` (clouded.cpp:1818) from `seal` (played.cpp:323,
only if `sPlayedComplete` and the played file is open), `ownend` (played.cpp:339) and `lostsave` (played.cpp:270, only with
`lostsimkeep`). Order in `CbSaveHook.SaveGameHook` (CloudedBorn.cs:1948-1953), right after `SaveGameOrig` returns 0 and not
travel: PlayedSeal, HmSave (ownend), LsWrite (lostsave), all synchronous `DiagLine` calls with no sleep, inside the SbRun
write. Player, forced, background and queued saves (SbLater, SbQueueLater, new-name tries) all write through that hook, so the
list is written before another save can start. `g_swDone` is emptied only at the next native save start (savewrite.cpp:1001)
and set on result 0 (:1016). A refused save writes no list and keeps it in memory. Travel saves (`SaveTravelHook`) and the
kept old bodies `_v035`/`_v034` send no lost line, as before. Cost of the third hash: not measured.

`g_swKeepStrict == 2` traced [verified by reading]: no code change needed. It is the clear-NPC copy-only save
(`ClearNpcCore.CopyRun`, op 12 id 2). The barrier's copy write (CloudedSaveBarrier.cs:651) calls `CnCopy(ea)` without
`SgKeepWrite`, so nothing re-arms strict 1 or 0 over it. The info step copies, returns 11 (copy made or failed), and :727
calls `SbNewName`, so SaveHook writes under a new name; `copy` is only true when a new name can follow (:625). `over`
clears `copy` before that, and `SbRunOnce` disarms a left-over request (:598). Never-refuse (ab4c41132) is not merged.

Open checks, in run order:
1. C:\ts3wt\save-join-1228-m.sh (saveaudit, savebarrier, saveguard, directsave, compile 1.67 and 1.69).
2. Native build, `selftest.exe --played`, `--clouded`, `--savekeep 1..14`, full native selftest.
3. clearnpc selftest (copy-only path).
4. Mutants: the four in CloudedSaveBarrier.cs, the new one at clouded.cpp:1817.
5. Game: save with a Sim on the lost list, then load from the menu.

## Tenth pass (2026-12-28, review fixes, NOTHING compiled or run)
- Fixed: SbBusyTell inside the harness cut and in the `owed` harness (SbNewFile removed); relisted queued save not told lost or written
  twice; lost-own-name saves get their free name at the write (SbReq.NewName); a failed queued save retried once with no quit held;
  late task (SbTellLate) and late save that throws listed once; busy notice reworded; no second listing with saving off.
- Also: overlap mutant "the options refusal is not told" had a stale anchor. `owed` stub already had Bare (review wrong there).
- Open, in order: 1 savebarrier/run.ts (compile; list rows that expected kSbLaterLost after one failed queued save now see a retry).
  2 saveaudit (cuts the save code; may need SbLateRetry / sSbRelisted stubs). 3 saveguard, clearnpc, directsave, cloudedindex.
  4 managed build. 5 rows missing: late save that throws (finally path), saving off + late, a name taken between listing and write.
  6 older open items above.

## Eleventh pass (2026-12-28, never-refuse merged at 75f5bc1ff; NOTHING compiled or run)

Who takes over a refusal [by reading; rows marked GAP are not fixed]:

| Refusal site | Takes over | Name | Notice |
|---|---|---|---|
| Options menu or SbRun while another save runs (SbOptionsRefused, SbRun busy branch) | SbBusyTell queues it (one retry) | the asked name; Save As asks | "Not saved yet. ..." |
| Kept name, no copy armed, damaged (SbRun kept branch, SgRefuse) | SaveHook | free name, up to 3 tries | CopyNewNameNotice |
| Sim not put back (SbNewName) | SaveHook | free name | SbNewName text, then CopyNewNameNotice (possibly two: check) |
| SaveHook: all new names fail | SaveHook writes over the old save behind a copy or set-aside | old name | OverNotice; town move not written: MoveFailedNotice |
| SaveHook: no copy and no set-aside | nobody | none | kSepFailed / MoveFailedNotice. GAP: no further attempt |
| SgNotWritten with a SaveHook above | SaveHook | free name | CopyNewNameNotice |
| SgNotWritten without (direct SaveGame, world change) | nobody (CloudedSaveGuard.cs SgNotWritten else branch) | none | kSgNotSaved. GAP: queue one new-name save here (`SbQueueLater(SbAsked(), false, true)`, set sSbRelisted) |
| Saving switched off during the wait | SbOwe (trip recheck) | asked | its own |
| Hung save, dropped after 10 min | SbLateRetry / SbTellLate, listed once | free name | "Not saved yet" / "did not finish". GAP: after SgNotWritten's "not saved" this is a second, contrary notice |

To check: the write over a kept name re-enters SbRun, where SepKept.Refuses may return 11 again [inferred].
Added: saveaudit stubs and rows "late save that throws", "saving off during a late save".
Still missing: row for a name taken between listing and write (SbReq.NewName in the worker).
Town move: SaveHook now writes over the old save after the new names fail (new in this join); rows that expect the move to go ahead unsaved there need a look.

Run in this order: C:\ts3wt\save-join-1228-m.sh (saveaudit, savebarrier, saveguard, directsave, both managed builds), clearnpc, cloudedindex, savekept, householdexempt, native build + selftests, mutants (CloudedSaveBarrier.cs, CloudedSeparateSave.cs, clouded.cpp:1817), then the game check.

## Twelfth pass (2026-12-28, stopped at the context cap; NOTHING compiled or run)
Refusal table rows that changed (the rest of the Eleventh pass table stands):

| Refusal site | Takes over | Name | Notice |
|---|---|---|---|
| SgNotWritten without a SaveHook (direct SaveGame, a trip), late task included | SbListLost: owed, written once by SbOweStep | free name at the write | one "Not saved yet. ..." (4c4d9e646) |
| SgNotWritten during a town move | nobody: the world's end drops the list | none | kSgNotSaved. OPEN |
| SaveHook: no new name, no copy, no set-aside | SbListLost, one more new-name try; old save not written over | free name | one "Not saved yet. ..." (d827d48ac); a move: MoveFailedNotice |

Case of the second row: not a "refuse" case. Writing over is out (no copy of the last good save), so it is retried under a free name.
Open, in order:
- 4 confirmed by reading: two notices (SbNewName text, then CopyNewNameNotice), and the second wrongly says "could not be copied".
  Likely fix: in SaveHook say CopyNewNameNotice only if the run has not already told it (SbNewName also serves the worker and SaveHook-less paths).
- 5 (write over a kept name refused again, barrier ~446), 6 (name recheck in SbRetry and its missing row), 7 (town-move rows): not looked at.
- Write-over itself fails (OverNotice saved=false): no further attempt either.
- With kCloudedSaveQueue off a late unwritten save can still give two notices.
- Then compile and run in the Eleventh pass order (savebarrier and saveguard got new rows).

## Thirteenth pass (2026-12-28; NOTHING compiled or run)
- 4 fixed (94789c076): SbNewName's notice stands alone; SaveHook adds only lots still out. The new save's name is then not stated.
- Write over the old save fails: fixed (f977784a0), owed once under a new name, one notice.
- SgNotWritten during a town move: no safe way found. The old town's state ends with the world; an owed entry
  would write the new town's game (possibly not settled [inferred]), and the rule "an owed save never reaches
  another town" forbids it. Old save untouched, player told (kSgNotSaved).
- Queue off: fixed (c2d69eafe), one notice.
- 5 not a fault by reading: the write over passes newName=true, so SbRun's kept branch writes (sSgKept) instead of
  returning 11. Left: that path can add "saved under this name" beside OverNotice (two notices, both true).
- 6 not a fault in practice [inferred]: SbRetry picks the name right before SbWrite under the claim; row added for a taken name.
- 7 (town-move rows against write-over after new names fail): NOT looked at.
- Run order: as in the Eleventh pass; savebarrier and saveguard got new rows and three new mutants in CloudedSeparateSave.cs
  (two for the Sim notice, one for the failed write over) and one in CloudedSaveBarrier.cs (queue off).

## Fourteenth pass (2026-12-28; NOTHING compiled or run)
- A Sim not put back and the new name: one notice from SaveHook (`SaveRun.sSgSimOut`), lots out included. SbNewName itself is silent.
  With no name to go to (no copy, no set-aside) the Sim is told by itself beside the failure notice.
- CopyNewNameNotice no longer says the old save "could not be copied": a kept name, a taken name or a write not written lead there too.
- Town move: rows for new name, no name, copy failure and write-over existed; added direct SaveGame during a move (one mutant).
- Open: SbLate after SbNewName tells only SbTellLate, not the Sim; SgCopyTell may name the new save in a second notice when lots are
  copied during the retry [inferred].
- Run order: as in the Eleventh pass; saveguard rows changed, new mutants in CloudedSeparateSave.cs (two) and CloudedSaveGuard.cs (one).

## Fifteenth pass: five review findings (not compiled, not run)

- Fixed in 8cd9ba69e, ec7f4cce1, 692f1524c: the worker's failed write over is told; a Sim not put back is told on the write over and the world-change exit, and not again after a retry that warned (`SaveRun.sSgWarned`); `SbNewName`'s `sSgSimOut` has an overlap row and mutant; a listed request under the old name promises no new name.
- Run after the timing window: `tools/selftest/saveguard/run.ts`, `tools/selftest/savebarrier/run.ts`, then `tools/selftest-all.ts`, then the new and changed mutants.

## Sixteenth pass (2026-12-29): red suites, stopped at the context cap
- householdexempt green (523f8263f): stale repair-gate pin dropped (the live, stronger pin stays), barrier shape gained SgNotWritten. No exemption lost.
- PRODUCT FAULT, not changed: DeleteHook.Hook (CloudedSeparateSave.cs:511) no longer calls SgReplaceDelete (dead code since the join). bffbb7326 had
  `return SgReplaceDelete(name) || Orig(name);`. A Save As "replace" lets EA delete the old save: no .keep rename, no replace note. Needs a decision.
- saveguard: 543/543 main part ok (7eb5ec05e); SepSaveTest throws in ReplaceKeepsOld because of the fault above. With the line restored as a scratch
  test: 4 more FAILs (every name taken; town move no new name; town move locked + full disk; Sim + lot out + new name) and a throw in NewNameFails.
  Not analysed. Log build/save-join-1228/save-join-1228-saveguard-wired.log.
- saveaudit: SbBusyTell stubs now 4 args; next error: f2-travel defines SbLate, SbNewFile, SbBusyTell twice (run.ts lines 312 and 316).
- savebarrier (sSbTask, SbReq, sSbList, kCloudedSaveQueue missing in SaveOverlapTest), clearnpc, unloaddesim: not looked at.

## Seventeenth pass (2026-12-29): lost wiring restored, stopped at the context cap

- d62a5c6e8: DeleteHook.Hook calls SgReplaceDelete again (lost in the join).
- Searched for more (declarations in CloudedSave*/CloudedSeparateSave used once, call and class counts against bffbb7326 and 4cd0127b5): no other clear merge loss found [inferred from counting and spot reads, not every call path read].
  Replaced on purpose: DeleteHook's sSgOurs clearing (SgWrittenOver); DsRefuse dialog and DsRefuseText (notices only, a8de15547, 3fad433eb); kRefused/kWarned (CloudedSaveManifestCore.Notice);
  SbNewFile (SbBusyTell 4 args); SgSay(kSgNotSaved) sites (SgNotWritten / SbListLost); the `if (name == null)` exit of the new-name retry (write over behind a copy).
  SgKeepsOld has no product caller (bffbb7326 had none either; 4cd0127b5's call replaced by SgCopyFirst, `keep = copy < 0`).
- saveguard on d62a5c6e8: main part 543/543; SepSaveTest 4 FAILs and a throw, log build/save-join-1228/save-join-1228-sg.log. Nothing changed for them.
  - "every name taken", "town move, no new name either", "town move, locked old save and a full disk": the save is now written over the old one behind a copy or rename
    (3fad433eb, 2026-12-28); the rows still expect "not written". Likely stale rows [inferred]; they never ran because ReplaceKeepsOld threw first. Next: rewrite to require the .keep copy and the notice.
  - "a Sim, a lot out and the new name": got the lots text first, row wants the Sim text first. Cause not read (start at the CopyNewNameNotice block near CloudedSeparateSave.cs:418).
  - NewNameFails KeyNotFoundException: Files["old.keep-1"] missing, or an earlier key; check how the CloudedIc stub op 19 maps to SbKeepOld(file, 1). Cause not read.
- Not done: saveaudit duplicate stubs; ts3fixes compile of both editions (only the saveguard harness compiled the changed file).

## Eighteenth pass (2026-12-29): SepSaveTest rows, stopped at the context cap

- Compile of ts3fixes: 1.67 and EA 1.69 ok at d0e5d8052 sources.
- PRODUCT FAULT, not changed [verified by reading and by two red rows]: a town move whose write over the old save fails is
  cancelled although the notice says "The move goes ahead". SbRun marks the move again during that write
  (CloudedSaveBarrier.cs:489 MoveBegin, :528 MoveCancel = r != 0); CloudedSeparateSave.cs:408 takes the mark only before it,
  so CloudedTravelHold.cs:457 MoveHook sees it. Likely fix: `if (move) SaveRun.MoveTake(task);` after the write over's SaveOrig.
  Rows: "town move, no new name either", "town move, locked old save and a full disk" (they stay red until then).
- Write over behind a copy [verified by reading]: SgKeepFirst copies, else renames to .keep (op 25); neither (-1) writes
  nothing; 2 means no file. A full disk still renames. The player is told (OverNotice / MoveFailedNotice / SgRenamed).
- "every name taken", "Sim, lot out and new name", NewNameFails KeyNotFound: old test (stale row, leaked CloudedIc.Fail,
  stub op 19 a=1 that the product no longer sends). Fixed in 9e204e168.
- Still red in SepSaveTest, not read: "nowhere to go with a Sim not put back", "written over with a Sim not put back",
  "the write over fails: owed under a new name". First guess [inferred]: these rows never ran, and Save As over "Old" with a
  lot out now goes through the restored SgReplaceDelete (its "was not replaced" text comes first, no Sim text). Check whether
  the Sim is told on that path; if not, product fault.
- saveaudit: duplicate stubs removed. Still red: "f2-travel: shipped code", "keep-travel: shipped code", savewrite mutant
  "a new-name arm refuses a trip" survives. Causes not read. Log build/save-join-1228/saveaudit.log.

## Nineteenth pass (2026-12-29): town-move mark, Sim notice, stopped at the context cap

- d3effd35f: a town move goes ahead when the write over fails (mark taken again, keyed by the task). Both town-move rows green.
- Sim notice: a write that fails after a Sim could not be put back now keeps the name for SaveHook (CloudedSaveBarrier.cs
  after the "saved anyway" warning; second/last run merged into run in CloudedSeparateSave.cs). Shape row in saveguard/run.ts
  only; no behaviour test, no mutant line. "written over with a Sim" green.
- Still red, SepSaveTest unedited:
  - "nowhere to go with a Sim": old row [verified by reading]. Head refuses the first write, NewFails stops the retries before
    any write: no write ever checks the Sim, so there is nothing to tell.
  - "the write over fails: owed": broken setup [measured]. CloudedIc.Fail=false is overwritten by InSync, the replace goes
    through (copy + ReplaceFailedNotice) and the write over is never reached (listed=0). run(false,false) without it reaches
    the refused-name path but still not listed=1: not solved.
- Preview 8cb94ce3c does not have the town-move fault: its MoveHook always calls MoveOrig. This branch LACKS preview's
  MoveRedo / "move always goes" (136fd2723, 30e259d09, 27fd7cc8f): conflict expected at merge, MoveHook here still cancels
  a refused move.
- [inferred] in a real town move MovingWorldName is set, so SgNewNameFollows is false and the write over is not reached.

## Twentieth pass (2026-12-29): preview merge, stopped at the context cap

- db6c2bf95: clouding-final-1229 (8cb94ce3c) merged in. ts3fixes 1.67 and EA 1.69 compile. Native build
  (`build.cmd out-sj`, log build/save-join-1228/native.log) produced ts3native.asi; its self-check end not confirmed.
- Choices to check:
  - SbRun: preview's "a town move never overwrites the old save without a Sim" refusal stands before the lane's copy or
    rename block; kMove counts as ignored there.
  - DvRecheck returns names; for a move it is SbMoveLost and SbRun refuses the write.
  - Separate save: lane's retry loop, plus preview's sSgMoveRedo stop, SepNameIn/CnAny (tried names added to the listing)
    and MoveNewNameNotice.
  - Late save in SbRun: preview's "This save was not made" only for ignored kinds (move, trip, hold), with no requeue;
    other kinds keep the lane's requeue (`SbTellLate(string text = null)`). The message choice is open for Rodney.
- Not done: the nine suites (none run), the list of callers lost by the merge, check of conflicted test stubs (merged by
  token merge, never compiled). directsave/run.ts 'missed NPC: not rechecked' mutant may still have the old DvRecheck
  string.
- Next: fix that mutant line, run saveguard, savebarrier, savecomplete, directsave, savekept, cloudedcensus,
  householdexempt, tpgate, travelhold one at a time, then the caller audit against both parents (5f8cca201, 8cb94ce3c).

## Twenty-first pass (2026-12-29): suites, stopped at the context cap

- Native: full selftest.exe, `--clouded`, `--played`, `--savekeep 1..16` green on 1060e66d3 (private TEMP). The stop at
  clouded-test.h:2298 was `g_swKeepRes` left by an earlier test; test fix only.
- Product fix (WIP commit, not yet built by a suite run): a late travel hold got no "This save was not made" after the
  merge (`Ignored` does not cover kHold, the hold runs SbRunOnce so no retry either). SbRun now tells it too.
  SaveOverlapTest has new move/trip rows; hold is a shape row in savebarrier/run.ts. savebarrier NOT run.
- saveguard: duplicate `Simulator.CurrentTask` stub removed, compiles; red row left: "list: a later good write of the
  same save clears the earlier warning" (SaveGuardTest.cs:957; old test or product not judged). SepSaveTest rows
  "nowhere to go with a Sim" / "write over fails: owed" not repaired.
- savecomplete: red, 2nd half of the "barrier: page-ins ... EA write last" regex in run.ts (after SbSnapshot: the
  DvRecheck / SbLate part) does not match the merged code yet. Probe: C:\ts3wt\save-join-1228-re.mjs.
- Not run: savebarrier, directsave, savekept, cloudedcensus, householdexempt, tpgate, travelhold; managed build of the
  product fix.
- Left over, untracked: native/ts3native/save-join-1228-sel.cmd (selftest.exe-only build), C:\ts3wt\save-join-1228-*.mjs,
  C:\ts3wt\save-join-1228-tmp. Delete not allowed by the hook; do not commit them.

## Twenty-second pass (2026-12-29): managed compile, saveguard, stopped at the context cap

- Managed compile of bcbee81f2: ts3fixes 1.67 builds, 0 unresolved refs (build/save-join-1228/ts3fixes.package).
  EA 1.69 NOT rebuilt: C:\ts3wt\save-join-1228-tmp\assemblies-ea169 holds build output, not game DLLs; use
  game-copy/assemblies-ea169 as TS3_REF_DIR.
- Late save notice checked by reading (CloudedSaveBarrier.cs:756, SbRun SbLateRetry): move, trip and hold get the
  notice; other kinds are listed under a new name. No code change.
- SaveGuardTest "later good write clears the earlier warning": test fault (AsideNow = -1 leaked from the case before,
  so the first write was refused). Fixed in the test; saveguard 594/594 ok.
- SepSaveTest still red, verdict open:
  - "nowhere to go with a Sim": writes are Old (fails on Lot9) then "Old - separate" (fails); notices are
    SepKeptNotice and kSepFailed, no SimStays, so run.sSgSimOut was null. Next: check whether the SbRun head regex in
    run.ts still includes SepJoin before the stub sets sSgSimOut (inferred: harness, not product).
  - "write over fails: owed": write over failed, OverNotice told directly instead of listed. Inferred: sSbTask left
    equal to the current task by an earlier case; check before judging the product.
- cloudedcensus limit 240 to 420 s (the later duplicate key was the one in force).
- Not run: sepsave fix, savecomplete, savebarrier, directsave, savekept, cloudedcensus, householdexempt, tpgate,
  travelhold.

## Twenty-third pass (2026-12-29): sepsave green, short step before a restart

- Both sepsave rows were test faults, proven by trace. "nowhere to go with a Sim": the new name failed before the write
  stub, so no SbRun ran that could set the Sim not put back; it now fails inside the write. "write over fails: owed":
  `CloudedIc.Fail = false` let copy-first succeed, so there was no write over at all (and the worker row passed hollow);
  both now use the "every write fails" setup. The only direct notice is the delete step's kept-file one; the failure is
  listed once. The SbRun head regex and sSbTask were not at fault. Two save queue shape rows were stale regexes.
- saveguard 594/594, sepsave 1306, source shape 43: all ok.
- EA 1.69 compile ok (TS3_REF_DIR = game-copy/assemblies-ea169, out build/save-join-1228-ea169); refs-resolve-check ran
  against 1.67 assemblies only.
- Report only, not fixed: savecomplete FAIL "barrier: page-ins and flush in the settle pass, snapshot after the settle,
  EA write last"; directsave FAIL "recheck right before the write"; savekept does not compile (SaveKeptTest.cs:73-77
  duplicates sCdOwn, SaveSleep, CbDropArchTwins, CbWorldStartReplay, CwtReplay of lines 46-51).
- For review: when the copy succeeds and the write then fails, the save is told (rename the .keep file) but not listed
  for a new name. When the failed write over is listed, the earlier "was not replaced ... not deleted" notice stays.
- Not run: savebarrier, cloudedcensus, householdexempt, tpgate, travelhold, gate, full selftest.

## Twenty-fourth pass (2026-12-29): three red suites green, two more found

- Green: savecomplete (30 shape checks, mutants 16/16 + order 5/5), directsave (41/41), savekept (29/29, 20/20),
  saveguard 594/594, sepsave 1306, cloudedcensus, householdexempt (135/135), tpgate (46), travelhold (37).
- Product order in CloudedSaveBarrier.cs was right (page-ins and flush, settle, snapshot, recheck, late check, EA write
  last). Test patterns only; new EA-write-ahead mutants are killed.
- householdexempt: sites.json lists the two lines the family switch test was split into (same logic).
- **savebarrier still FAILS (13 rows in SaveOverlapTest).** It did not compile (duplicate sTold/SgSay, SbListLost in
  the slice); fixed. Left: "[*, new name, copy *] old save untouched, told" wants "under a new name" from SbRun, but
  SbNewName only sets sSgSimOut and SaveHook tells it (read, not proven): check the SaveHook notice, then move the
  row. Also "[go-on copy fails, save] refusal texts: 0, want 1": not looked at.
- Design, read only: (a) copy kept + EA write fails tells the .keep rename and lists no retry: keep (a failed write is
  usually disk trouble, the player can save again, SbNoteWrite repeats the warning next world). Possible later: rename
  .keep back automatically when no .sims3 exists (native). (b) "was not replaced ... not deleted" stays true when the
  later write fails; no change.
- Not run: gate, full selftest.

## Twenty-fifth pass (2026-12-29): the 13 savebarrier rows, test faults; more red behind them

- 12 "new name" rows: stale. SbNewName sets sSgKeepOld and sSgSimOut (CloudedSaveBarrier.cs:825-826), SaveHook tells the
  Sim and the new name in one notice (CloudedSeparateSave.cs:421; written over 461; nowhere to go 436; world change 365).
  Text checked by exact equality in SepSaveTest "a Sim and the new name: one notice"; with line 421's notice removed the
  sepsave test fails (crash on a null notice).
- 13th "go-on copy fails, save": stale. It ran with sFollows false (no go-on, written over, rule 12-27) and wanted a
  refusal text. Now both rows run with a new name possible: old save untouched, Sim handed to SaveHook, 0 refusal texts.
- sSbRelisted added to PROCESS_WIDE (read against the current task; a mismatch tells or writes once more; read only).
- Late owner (CloudedSeparateSave.cs:360 returns on SbLate with no text): read only, not traced.
- **savebarrier still red**, hidden before by the overlap rows (run.ts exits early):
  1. build/selftest/sblater.cs line 31 does not compile ("public public", stub template near run.ts:266 prefixes a
     `public` the matched core text already has), so "queued save: a throw is told" fails and its 88/90 kills are hollow.
  2. Stale anchors `if (!sSbList.Remove(r) || ok) continue;` (DisposeSpread.cs:333 gained `|| sSbRelisted == ...`) and
     `if (!listed.NewName) tell` (CloudedSaveBarrier.cs:397 is in the SbListLost text: belongs in oweMut).
  3. 3 overlap mutants survive (43/46): "move answer is read twice", "refused save underneath clears the other save's
     alarms", "first save with a lost Sim is refused, no new name asked". The last one's anchor
     `SaveRun.Cur.sSgKeepOld = true;` now hits an earlier line than SbNewName (read); check the other two the same way.
- savecomplete (16/16, 30 checks), directsave (41/41), savekept (29/29, 20/20), saveguard 594/594, sepsave 1306 green.
  No product change, so no 1.69 compile. No gate, selftest-all, game run or push.
- Copy kept + EA write fails (recommend, not built): the save list shows nothing under the name if the write left nothing
  (.keep-... is not a .sims3 name; inferred, not checked in game). Auto rename back is small and safe if native renames
  only when `<name>.sims3` does not exist at all (MoveFile without replace fails on an existing target); anything there,
  partial included, stays and the .keep stays with today's notice.

## Twenty-sixth pass (2026-12-29): late return traced and fixed, stopped at the context cap

- `CloudedSeparateSave.cs` late return (`saved || SbLate()`): the player is told by SbRun before SaveHook returns
  (`SbLateRetry` at the two sites in `CloudedSaveBarrier.cs` SbRun, then `SbBusyTell`, new name). Move: `MoveHook`
  (`CloudedTravelHold.cs:511-513`) redoes the save, else tells kMoveUnsaved. Late before SaveOrig: `SbTellLate`.
- Fixed two faults there. (a) SbLateRetry returned silently when saving had gone off (trip during the hung write):
  condition removed, the listed save waits until saving is allowed. (b) copy failed + late failed write told twice
  ("saved under a new name" and kSepFailed): SaveHook stays quiet when SbRun already listed it.
- Tests: overlap row "late in EA's write, saving off by then", sepsave "late, listed True/False". Both fail with
  the fix reverted (checked by hand), pass with it. saveguard 594/594, sepsave 1312, source shape 43, savebarrier
  overlap rows ok. EA 1.69 build ok (build/save-join-1228-ea169); its refs-resolve-check line names
  game-copy\assemblies, so the check itself ran against 1.67.
- Not checked: whether the two new `// mutant:` lines are picked up and killed; a late move's texts ("This save
  was not made" then a successful redo) left as before.
- NOT DONE: tasks 2 (sblater.cs "public public", 2 stale anchors), 3 (3 overlap survivors, still 43/46), 4 (other
  mutant runners), 5 (savecomplete, directsave, savekept not rerun; savebarrier still red for the reasons above).

## Twenty-seventh pass (2026-12-29): savebarrier stub fixed, stopped at the context cap

- Fixed: stub compiles; `run()/overlap()/laterRun()` return null on a compile error, `verdict()` prints it, never a kill
  (37f0e1da0). Stale and non-compiling anchors updated. savebarrier still red on 5 survivors: base rows all pass,
  source 8/8, overlap 43/46, queued save 88/90, no compile errors.
- Survivors, read only (not proved, no test written):
  - "move answer is read twice": not equivalent (second `MoveTake` would answer true again). Test: take twice after a
    refused/stopped move in SaveOverlapTest.cs near line 260.
  - "refused save underneath clears ... alarms": the anchor now hits the `moveLost` line (CloudedSaveBarrier.cs:691)
    first, not line 699. Test a town move with a lost Sim under another save; add a second mutant for the 699 line.
  - "... no new name asked": the anchor now hits `SbMoveLost` (:607), not `SbNewName` (:826). Retarget to :826 and add
    a separate mutant + test for :607.
  - `!Instantiator.kCloudedSaveQueue || ` (DisposeSpread.cs:284): likely equivalent, `SbQueueLater` :291 refuses the
    same way and `SbTarget` (:192) only reads. Not proved (`SbAsked` not read). Runner has no equivalent list.
  - `&& sSbRelisted != Simulator.CurrentTask.Value) ok` (DisposeSpread.cs, SbWork): needs a row whose failing write
    sets `sSbRelisted` (CloudedSaveBarrier.cs:373/403, DisposeSpread.cs:376).
- NOT DONE: survivors (task 3), `// mutant:` lines of 3134e99aa (4), savecomplete/directsave/savekept/saveguard/sepsave
  rerun (5), other suites' mutant runners and compile errors (6). No gate, selftest-all, game run or push.

## Game test (2026-12-29, package E): drafted, nothing built or run

- `tools/harness/queues/drafts/save-join-1229.json.draft` + `.BUILD.txt`. Jobs: matrix `overwrite` (smoke: a lot out, save over twice, `.backup` = previous), repro `save-join-saveas-sv` (Save, Save As new, Save As over a name must log the `.keep` rename, reload, no lot emptied), matrix `travel` on BP. Damaged-page queues (lot-repair, page-copy) left out: rare faults.
- Dry run with --no-preflight: 3 of 3 jobs, reach 0 errors; exit 2 from the missing pins.
- Not in this queue: own-interaction saves (`save-own-1228-ea`, repin to the join package), a queued save then quit or Edit Town, a plain save during a trip.
- Gate still lacks: native build + builds.json rows naming this branch (asi, ini, ts3fixes), fix-ledger row for the join, a design doc for the join (member docs 1061, 1070, 1071, 1074) with pre-mortem and static review, mutation record, selftest-all stamp, queue with real pins and `gateBranch`.

## Gate preparation (2026-12-29 22:00 PHT, stopped at the context cap)
- Version string now `0.36.380-savejoin1229` (not yet checked against other branches' strings).
- EA 1.69 asi built from this head: `native/ts3native/out-sj-ea169/ts3native.asi` (not registered). Script: `C:\ts3wt\_selftest-logs\save-join-1228-build.cmd`
  (also runs `selftest.exe --clouded` and `--savekeep 1..15`; logs `save-join-1228-*.log` there).
- Draft queue finding [verified, EA 1.69 IL `OptionsModel.SaveGameSynchronous`]: the name dialog, `SaveFileNameExists` ("replace?") and
  `DeleteSaveFile` run only when `SaveName` is empty or `forceSaveAs`. The agent's `save_game` calls `SaveGame(true, asNew, false)`, so it never
  raises "replace?": job `save-join-saveas-sv` cannot prove the `.keep` rename. Drop it (and its `save keep:` / `clouded:` regexCases) from the
  queue. Save As over a name stays unproven in game.

Remaining, in order:
1. `TS3_REF_DIR=game-copy/assemblies-ea169 TS3_BUILD_DIR=build/save-join-1228-ea169 node tools/setup/build-fixes.ts`.
2. ini: `node tools/ea-ini.ts --out native/ts3native/out-sj-ea169`, take `ts3native-ea169-rc.ini`.
3. Copy asi, ini, package to the main checkout's `game-copy/ts3*.save-join-1228-ea169`, `builds.ts add` each with `--commit`,
   then `builds.ts register save-join-1228-ea169 --lineage save-join`. builds.json rows name bugfix/save-join-1228.
4. Queue: move the draft to `tools/harness/queues/save-join-1229.json` without the Save As job, `logRequire` version `savejoin1229`
   (+ its regexCases), dry run exit 0.
5. Gate papers: fix-ledger row, PLAN.md line, `docs/12394-*.md` (reserved, `doc-12394`; design, pre-mortem, static review by reading), docs/index.md line,
   mutant list.

Not run: `--clouded` / `--savekeep` after the preview merge and on this version string (the 110 s wrapper ended during the selftest.exe compile).

## Seventh pass (2026-12-29, stopped at the context cap)
- ae87e2730: ts3agent `save_game` takes `save_as: true` (EA's forceSaveAs); save-join-saveas-sv answers the name dialog and "replace?" by
  `auto_dialog key=` (`dialog_expect` holds the autopilot, which cancels the name dialog). savewiring test ok. Never run in game. The product
  hooks DeleteSaveFile (docs/1071), so the `.keep` line is still required. Agent package NOT built (`node tools/harness/build-agent.ts`).
- native/ts3native/out-sj-ea169/ts3native.asi 839a77a7c1ae5273 holds string 0.36.380-savejoin1229; `git log --all -S` shows the string only on this branch.
- Selftests: C:\ts3wt\save-join-1228-st.cmd (builds out-sj-st/selftest.exe, --clouded, --savekeep 1..16) was running in the background at the
  stop: log C:\ts3wt\save-join-1228-st.log, per case save-join-1228-st-sk<n>.log. Result not read here.
- Left: ini + ts3fixes (`tools/setup/build-fixes.ts`, EA 1.69 assemblies; see save-join-1228-build.sh) + agent builds, builds.json rows,
  queue pins (agentPackage becomes the new one, diag regex clrel1228 -> savejoin1229), rename draft to queues/save-join-1229.json, dry run.

## Eighth pass (2026-12-29, gate papers)
- docs/12394-save-join.md (design, pre-mortem, static review, mutant list), index, PLAN.md and fix-ledger lines. Draft queue diag regex -> savejoin1229
  (no dry run after the edit). Still missing: ini + ts3fixes + agent builds, builds.json rows, queue pins and rename, selftest-all stamp, mutation record,
  `--clouded` / `--savekeep` result (selftest.exe was still running; st.log showed only "built").

## Ninth pass (2026-12-29 22:20 PHT, builds and pins)
- `selftest.exe --clouded` and `--savekeep 1..16`: all exit 0 (binary built from 574171017). The stopped run (pid 12012) was already dead. Wrapper with exit codes: C:\ts3wt\save-join-1228-st2.ps1 (1..15; 16 run by hand).
- EA 1.69 builds registered, lineage save-join-ea169: ts3native.asi 839a77a7, ini 4ef42623 (rc, replaced, see "EA ini fix"), ts3fixes 5aaae8ee, ts3agent 6accdc1d, all `.save-join-1228-ea169`.
- Queue `tools/harness/queues/save-join-1229.json` (draft and BUILD.txt removed), dry run exit 0, wait-progress audit waived. A Save As job with no `.keep` rename line of Repro-JoinA reads FAIL (logRequire), not VOID.
- Gate still lacks: selftest-all stamp, mutation record, the game run. Survivors and other open items above are unchanged.

## EA ini fix (2026-12-29)
- New ini `ts3native.ini.save-join-1229-ea169` 8fdb20da (queue repinned). Old ini 4ef42623 had all of `[EaCrashFixes]` at 0: the two devlist.cpp rows (0x610500, 0x610550, no EA 1.69 address) had no key in
  `tools/ea-ini.ts`, so they flagged the whole section (since a2104cfe6). Fixed with the hunk of c5dbe7ae9 (only `DeviceListLock` is 0 on EA,
  self-check guards whole-section zeroing). build-fixes.ts now passes `TS3_REF_DIR` to refs-resolve-check (`--game`).

## 12-29 last test work
- Merged redemptor/save-join-tests2-1229 (ff3515a474). saveaudit f2-travel, keep-travel, savewrite new-name mutant and clearnpc "warned only after..." were stale test models, fixed. Product src differs from 574171017 in markers only.
- Open (inferred): a late save (SbLate) in SeparateSave returns without the SimStays notice although DsTold already marked it warned.
- cmd start /low /b /wait reports rc=0 on FAIL: read the log, not rc.
