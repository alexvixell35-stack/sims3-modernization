# 1061. A lot that cannot load: copy first, then save

Branches `bugfix/clouding-separate-save-1227` and `bugfix/copy-first-save-1227`, from dev/master 955fc05bd. NOT RUN in the game. docs/1060 is not on dev/master, so this is its own doc.

## 1. Design

Rule (Rodney 2026-12-27): never stop the player. Warn, copy, repair after. This replaces the 2026-12-26 design ("refuse the save and name the lot"), whose text is in git history (955fc05bd..4670ab8ec) and in parts of section 4.

| Case | What happens at this head |
|---|---|
| What is refused | nothing by the mod's checks: a save, trip or town move goes; at the write the checks only choose what the copy covers. EA's "not saved" answer (11) remains when saving is off at the write (the save is then postponed) and for a save asked outside a task over a running one [verified in code] |
| Save with a lot out | every save retries the lot; at the write a full copy (`.keep-<time>`) is made first, then the save is written; notice names the lots [verified in code] |
| No copy possible (not armed, or the copy failed) | the old file stays; the game is written under `<name> - separate` and the player is told [verified in code] |
| Save As over a name, first save in a new town, Passport | lots are paged in first; one still out: EA's delete is skipped, the old file kept, the save goes to a new name [verified in code, EA sites verified in IL] |
| Copy and new-name write both fail | notice "The separate save could not be written. Your earlier save was not changed." [verified in code] |
| EA method of the separate save missing, or no copy and no separate save | the save is written, with a warning [verified in code, selftest `saveguard`] |
| A dead Sim's urn does not come back | the trip is not held. A lot that is in with such an urn counts as short: full copy and warning, then written. A parked urn never refuses; a linked urn is skipped unless its reattach failed; the Sim is linked before the field copy [verified in code] |
| Known gap: a lot stays out in a written save and holds an urn's Sim | the page was taken after the urn gave up its Sim, and the held description is memory only: after a reload the grave is empty. Only the `.keep-<time>` copy still has it (no copy if the death is newer than that file, or no copy was possible). Unrelated NPC dead only (`UrnDecide` refuses household, relatives and haunting) [inferred from code order, not run in game] |
| Trip or town move with a stuck lot or a failed check | goes, with a notice that names the lots [verified in code, selftest `travelhold`] |
| Save that waited behind another, or was postponed | keeps the name it was asked with and runs synchronously, so a failure is seen [verified 1.69 IL; not run in game] |
| A trip destroys the waiting save, or saving is off at the write | the save is owed and written after the trip, in the destination world, under the asked name; a Save As with no name yet only gets the "did not happen" notice; a town change drops it and says so [verified in code, not run in game] |
| Edit another town, or return to the old town, with a waiting save | both wait for it (hooks on the Edit Town button and `TransitionToLoadMovingSave`) [verified in code; that EA allows a save there is partly inferred] |
| Second save while one writes | queued, section 6 (`kCloudedSaveQueue`, default ON) |
| Quit or load while a save is queued or running | held until it ends; one notice. After 600 s (`kSbOverMs`), or when the queued task is gone, the held quit goes with a warning; that warning is drawn over a closing world, so the save's name also goes to `ts3native\save-lost.txt` (native Carry op 24) and is told once in the next world, after a quit to Windows too, then the file is deleted; no dialog, no wait, nothing in the save [verified in code; showing it in game not run] |
| Queued save fails with a quit or load held | one more try under a new name, notice, then the quit goes. Both fail: notice, the held quit is dropped and the game stays open, as EA does after a failed save-and-quit (`SaveGame` false, no transition) [EA part verified in 1.67 and 1.69 IL] |
| EA refuses before its name dialog (`IsSaveDisabled`, modal window, screen grab) | takes the failed-save path, not read as a cancel [verified in code and 1.69 IL] |
| Player cancels the name dialog | no failure, no notice [verified in code] |
| Compaction's own reload | not held by the quit/load hold [verified in code; see finding 3] |

How a normal save gets its name (EA 1.69 IL, `OptionsModel::SaveGameSynchronous(bool forceUseSaveName, bool forceSaveAs)`): name dialog only if `SaveName` is empty or `forceSaveAs`; Save As over an existing name asks and then calls `DeleteSaveFile`; success sets `GameStates.LoadFileName`. So setting `SaveName` and calling with `(true, false)` takes the same steps as EA's Save As without its dialog and delete [verified in IL]. The Steam 1.67 IL was not compared for this.

Build: `mods/ts3fixes/src/CloudedSeparateSave.cs`, `CloudedSaveGuard*.cs`, `CloudedSaveBarrier.cs`, `DisposeSpread.cs`. Switch `kCloudedSeparateSave` (default ON; off changes nothing while the save guard is armed, because a failed copy still needs a new name). Read-back line `separatesave: on`.

## 2. Pre-mortem

| Failure | Effect | Guard |
|---|---|---|
| Save fails with a quit held | progress lost unwarned | one retry under a new name; both fail: the quit is dropped |
| EA refuses the save, read as a cancel | quit goes, nothing saved | `SgSaveRefused` tests EA's own entry conditions |
| Cancelled dialog read as a failure | a second dialog, quit dropped | `sSbCancelled`, only when EA left `SaveName` untouched |
| Compaction reloads under a queued save | the queued save is lost | `sSbOwnLoad`; not enough, finding 3 |
| Copy and write both fail (disk full) | player thinks it saved | notice; old file untouched |
| New name already exists | a save is lost | first free name, tested with EA's unhooked test; own file reused only if nothing is lost by it |
| Lot missing in the written save found later | old content gone | full copy before the write; `.keep` copies are never deleted |
| `.keep` copies fill the disk | later saves fail | size logged once per session; no player notice yet (needs a native op) |
| Hook not armed after a game update | a quit can drop a queued save | ERROR line in the log |
| Quit goes at the 600 s ceiling during a hung write | the last save may be damaged | not checked whether EA writes a temporary file first (section 4) |
| A trip destroys the waiting save | progress lost unwarned | owed save, retried once saving is allowed; world change tells the player |
| Owed save written under a name set in between | wrong file overwritten | the asked name is kept and restored after |

## 3. Static review

Builder's review [verified in code unless marked]: a queued save's retry and both-fail paths are covered by selftest `savebarrier`; refusal and cancel split, copy-first and new-name paths by `saveguard` and `SepSaveTest.cs`, EA's steps modelled from the IL. [inferred] `SaveFileNameExists` is not inlined; `SaveGame` runs in the task of `SaveGameSynchronous`; the "Not saved: these lots could not be loaded back" notice of `CslSaveRefuse` is no longer reachable for a lot that is out, since it judges at the write. Nothing is stored in the save.

Found by review of 5f3cd8be5, fix in the following commits:

1. A real write failure reads as a cancelled dialog when `LoadFileName` is empty and `SaveName` is set (`CloudedSeparateSave.cs:204`).
2. `OptionsModel.mUIDisableSave` is missing in `SgSaveRefused` (`CloudedSeparateSave.cs:166`).
3. Compaction's own reload can destroy a queued save (`Compaction.cs:221-229`).
4. No read-back log line for `kCloudedSaveQueue`.

Second review: fixed up to 8640e065e. Third review: FAIL on ed96ca119; fixes 52a2b54e8..35b52f442, head 8e0ec7f33 (selftests savebarrier, saveguard, saveaudit, compaction, travelhold, waitinglocals exit 0; 1.67 and EA 1.69 compile). Fourth review: FAIL, four points: (1) a destroyed waiting Save As in the options menu and (2) a quit while the owed save runs lost the save, fixed (`SbQueueSave(kind, saveAs)`, `sSbOweTask` / `SbPending`, behaviour cases); (3) Save As replace drops the old save, moved to lane `bugfix/saveas-keep-old-1228`, not fixed here; (4) the held quit's warning was never seen, fixed by the note file (section 1). Fifth review: pending.

### 3.1 Open minors, accepted for now (2026-12-28)

Nothing of this branch has run in game: every claim above comes from code, IL reading and offline selftests.

- `CloudedSeparateSave.cs:74`: with the save hooks on and `CbLive()` false it returns before the `SbLate` check, so a dropped Save As still deletes the old file [inferred, needs a save hung for 10 min].
- `CloudedSaveBarrier.cs:335`: the same task id releasing and claiming again keeps `waited`.
- `DisposeSpread.cs:313-317`: with a quit held the player can read "did not happen" and then "saved as X".
- A drop between EA's delete and the write (`CloudedSaveBarrier.cs:593`) loses the file; narrow window, not new.
- No behaviour test for review findings M2 and M4; M1 has a source-text check only.

### 3.2 Builds and queue for the gate (2026-12-28)

`ts3fixes.package.copy-first-save-1227` (Steam 1.67) and `-ea169` (refs `game-copy/assemblies-ea169`) from 90815ba2d; native `ts3native.asi.copyfirst1227[-ea169]` unchanged since 8a9b840d6. Queue `save-matrix-separate-save-1227-ea`: dry run green, not run; about 3 game jobs, up to 90 min each.

Queue ini: `ts3native.ini.copyfirst1227-ea169-eacrash`, because `ini.copyfirst1227-ea169` has every `[EaCrashFixes]` value at 0; only those values differ (17, from `ini.follow-up-fold-1224-ea169-eacrash`).

## 4. Open

- Not checked: whether EA's native save writes a temporary file first (a quit at the 600 s ceiling during a hung write); Save As postponed by a trip on vacation; the owed save in game.
- The repros `separate-save-armed-sv` / `-disarmed-sv` and queue `ea-separate-save-1227` still expect the 2026-12-26 refusals: rewrite before a run.
- The bullets below date from the refusal design and are history; section 1 applies.

- Save As over an existing name now loads all clouded lots first, also with carry-save; the cost is not measured.
- Keep data written by a page-in before `RcSaveBegin` is cleared by the save itself; thought harmless because those lots are in [inferred].
- A travel save and a town-move save write a lot that is out as empty, after a copy of the save. EA ignores a refusal there.
- New town saved under the old town's name after "Continue without saving": this is `LiveModeState` 03b0, so `LiveExistsHook` sees it. A lot that is still out keeps the old town's file, before the delete. All lots in and the player agrees: EA's normal replace, and we make no copy.
- EA's own test misses a typed extension: it compares the name with the names without `.sims3`. New town and Passport do not strip the typed name, so "Old.sims3" was "not there"; Save As strips it once, so "Old.sims3.sims3" was "not there" too. Each time EA then wrote `Old.sims3` without asking [verified in IL; whether the dialogs allow a dot is unknown]. All three hooks now take one `.sims3` off (any case) before EA's test. That is the file EA writes on every route, because it adds the extension only when it is missing. Typed on a forced route, "Old.sims3.sims3" is another file, and that one is checked.
- `<name>.sims3.sims3` typed in Save As over an existing save: EA asks, then calls `DeleteSaveFile` with "Old.sims3". That is the same call as in a normal replace: EA's `SimIFace.GameUtils.DeleteSaveFile` adds `.sims3` only when it is missing [verified in IL, EA 1.69].
- The Steam 1.67 IL was not compared.
- **Waits for Rodney's decision:** nothing sets `SepFilled`, so the separate save is never offered (section 5).
- A Passport replace whose upload takes long: while `Passport.mUploadSim` is set the freeze sweep waits 10 min, not 60 s, and the 60 s start again when the upload ends. EA never clears the field after a failed send (EA 1.69 IL), and a later `Passport.Notify` reads it, so the mod keeps its own "upload failed" flag instead, set by `OnPassportErrorNotify` and reset at the next `SaveAndEnd` (selftest `saveguard`). Not run in the game; an upload over 10 min is still swept.
- Sixth review, "a Passport send that fails to start counts as a running upload": not a fault [verified, EA 1.69 IL]. `SaveAndEnd` calls `SetUploadSim(null)` (`ldnull` before IL_016d and IL_0427) and sets the Sim (IL_0242, IL_04b5) only after `CreateHostMySimInvite` / `AcceptSendMeYourSimInvite` returned true, so a failed start leaves `mUploadSim` null. Every return of both send routes after the replace question passes one of the two nulls, and `SetUploadSim` has no other caller, so no stale value from an earlier upload survives (only an exception before the null would leave one; the 10 min ceiling ends that). This corrects "EA never clears the field" above and in the `sSgUpload` comment: only a failed upload after a started one leaves it set. No code change.

## 5. Filling the lot

| Way | What exists | Missing |
|---|---|---|
| Shipped lot | `ClSaveRow` (`native/ts3native/clouded.cpp:385`) turns a paged row into a born row by dropping `CL_PAGED` and `gen`; a born row is filled from the world file | a call for a lot whose page cannot be read, only for the separate save's manifest |
| Older copy | page files have a generation (`ClPageName`, `clouded.cpp:374`; `ClNextGen`, `:376`) | proof that an older generation is still on disk, and a row that names it |
| Previous save's lot records | nothing in the code; docs/1060 (another branch) has no GO for the record merge | the whole merge |

Smallest way [inferred]: in the separate save's manifest, point the lot's row to an older readable page, else make it a born row. Limit: the lot is then filled by the mod at load; without the mod the save file itself still has an empty lot. That needs a decision before `SepFilled` is set, because the rule says never an empty lot. Not built.

## 6. Second save while one writes (2026-12-27, offline only, NOT RUN in game)

- [verified, 1.69 IL] `OptionsModel::SaveGame(bool synchronous, ..)` has no second-save guard of its own. It sets
  `mSaveInProgress`; synchronous returns `SaveGameSynchronous`'s result, asynchronous starts `SaveGameTask` and returns true.
  The 1.67 IL has the same `mSaveInProgress` getter and `SaveGame` calls [body not compared line by line].
- [verified, 1.69 IL] Synchronous callers are UI flows: save, save as, quit, exit to main menu, world move. They act on the
  result, so a save that only got queued must not answer true to them.
- [verified, 1.69 IL] `SaveGameSynchronous` calls `Simulator.Sleep(0)` before the write, so a caller outside a task could
  not finish a save in plain EA either [inferred: `Sleep` throws there]. The two remaining refusals outside a task are
  therefore [inferred] unreachable from EA code; they answer 11 (not saved), so quit stays in the game and nothing is lost.
  No pending save is kept for synchronous callers for that reason.
- A second save in a task waits its turn. One gone over again while it waits is queued again, up to 10 minutes
  (`kSbOverMs`), then "another save is still running" is shown.
- A menu save outside a task over a running one (`SbLater`): one pending save, the newest request wins, also one made while
  the queued one writes.
- Notices are kept per save (`SaveRun.sSgSaid`), no longer in a process-wide string.
- Native: after the first full copy of a session the log says how many MB all `<name>.sims3.keep-*` copies take. No rotation.

Static review: `SbOver` leaves the gate before each wait and re-enters after it; `Covered` still ends a save that the newer
one already wrote. Pre-mortem: a stale gate (60 s) lets a save go over a slow one, the loop then writes again (one extra
write, no loss); world quit during the wait throws `ResetException` as before.

**2026-12-27 review fix:** our own `- separate` file is written over without a copy only when this session wrote it and no further lot is missing; else the next free name is taken and told. Open review findings: docs/handoff/copy-first-save-1227.md.

**2026-12-27 review fix 2:** a queued save that throws is told ("did not happen") and the queue goes on. EA quits without saving (`TransitionToLeaveInWorld`, `TransitionToGameStateQuitTask`) now wait for the queued save, ceiling 10 min. Not game-tested. [inferred] both run in a yielding task, and the queued save may write with the waiting quit frame on a task stack.

**2026-12-27 review fix 3:** a save gone over and given up is told for every kind; past the 10 min ceiling it is still written once more when the other save has stopped.

Known limit (fifth review, inferred): a lost-save note (`ts3native\save-lost.txt`) that can be read but not deleted (read-only file) is told in every world.

## 7. One save-request record (2026-12-28, design only, NOT BUILT)

Root cause of the six reviews: the target is read from `SaveName` late, and owed/queued saves live in single statics
(`sSbOwedName`, `sSbLaterWant`, `sSbLaterAs`, `sSbOweTask`).

Write condition [verified, EA 1.69 IL `SaveGameSynchronous` IL_0480-04a2]:
`forceUseSaveName ? mSaveName : (LoadSaveManager.GetCurrentSaveGameInfo().ID ?? mSaveName)`, read after
`Simulator.Sleep` (IL_035d). `SaveName` alone is therefore not the target when `forceUseSaveName` is false.

Record: `class SbReq { string Name; bool SaveAs; }`. `Name` = the file, with `.sims3`; null = Save As with no name yet.
Captured once, by the condition above, before the request's first yield. No task field: one worker runs the list.
List: `sSbList`, every request not finished and not owned by its caller (queued, owed). Same name (`SgSameName`) = one
entry, the newer wins. An entry leaves only when written or told, so a trip that destroys the worker loses nothing.

Who creates: `SbLater` (menu over a running save: add, start worker); `SbDestroyed` after a trip (waiter's own record,
added); the trip-during-wait recheck in `SbRun` (name = `info.ID`, the file EA passes to `LoadSaveManager.SaveGame`).
Who consumes: one worker task, started by `SbLater` or by `CbStep` when not busy, not travelling, saving allowed. It
waits for the running save, sets `SaveName = req.Name`, saves synchronously with `forceUseSaveName = true`, restores.
Failure: told; with a held quit, retried once under a new name (as now). Null name: EA's dialog (`forceSaveAs`).

Losing a request: name unknown (unnamed Save As destroyed, or `info.ID` null) = never written, told. Waiter destroyed
without a trip (quit, load) = note in `save-lost.txt` (today it returns silently). World drop, quit with no worker, held
quit at its ceiling = EVERY list entry (and the running one) noted; an unnamed one is told as "a new game", also next
to named ones.

### 7.1 `SaveName` has one owner (built 2026-12-28, not run in game)

At most one task owns `SaveName` (`sSbHeld`, `sSbBy`). Every save claims it after its waits and before EA's
`SaveGameSynchronous`, also when the name does not change (EA sleeps at IL_035d before it reads the name at IL_0494),
and releases it in `finally` after all that reads it. `sSbReal` is the player's name while the owner has a temporary one
in `SaveName` (`SbSet`). A nested call by the owner passes.

Ceiling (10 minutes on a live owner, `SbHung`): every waiter that is not queued reaches it, so "save as" waits and
"gone" saves do too. EA calls `set_SaveName` on its no-dialog path as well, not only for Save As. Only awake waiting
counts (each loop turn adds at most 1 s), so a sleeping laptop does not trip it. `SbDrop` marks the dropped owner's task
and `SbLate()` is the one rule until that task's outermost `SbRelease`, nested calls included: no claim, no `SaveName`
write, the write itself returns 11, and `SgPreEnd` is left to a newer save if one runs. Not covered: EA's own
`set_SaveName` from a name dialog answered after the drop. A late task also drops no claim itself (`SbHung`). Of the
options save's calls after `SaveOrig`, the far sidecar block is skipped when late; the other two write no save data.

Claim sites:
- `DisposeSaveHook.SaveHook` (options save): `SbLend` .. `SbGiveBack`, after the sidecar writes and `PlayedSyncKey`.
- `SeparateSaveHook.SaveHook` (EA `SaveGameSynchronous`, direct or in EA's save task): `SbLend` .. `SbGiveBack`, around
  the fresh-name write and the retry. It now writes the file current when asked, like the options save.
- `SbWrite` (list worker, its retry): `SbClaim` .. `SbRelease`.

Who tests the owner (`SbLent`): `SbLater`, the worker's loop, `SbQueue`/`SbWait` (in-task waiters; move and travel
kinds wait too, also in `SbOptionsRefused` and `SbRun`), `SbAsked`.

- Destroyed owner: `Simulator.GetTask(owner)` is null, so `SbLent` puts the player's name back and frees it. It is
  never asked about the running task (that is tested first) or about a caller outside a task (value 0).
  [inferred from the mod's other `GetTask` liveness tests; not checked in game]. Self-check at the first claim in a task:
  `save-barrier: GetTask(current) ok=0|1`; on 0 no owner is ever treated as dead (its name is then held until a world
  quit, and waiting saves wait with it). The lane's save matrix queue requires `ok=1` and forbids `ok=0`.
- World quit or load: `SbReset` calls `SbRestore` (name back, claim dropped).
- Outside a task while another owns it (no wait possible; the owner is stopped): the call gets its own name in
  `SaveName`, and the owner's name is put back after it. Nothing refused.
- Inside a task `SaveName` is never written under a live owner: the claim fails. A move or travel save therefore waits
  for as long as the owner lives (no 30 s ceiling for the owner), so it is written under its own name, up to 10 minutes.
- 10-minute ceiling (`SbHung`, real time): a move or travel save still waiting on a live owner puts the player's name back,
  drops the claim, logs one line and goes on. The late owner then writes no `SaveName` and does no retry (`SbMine`).

Limits:
- An in-task caller that cannot yield fails the claim, but `SaveOrig` still runs while `SaveName` holds the owner's
  temporary name [inferred; probably unreachable].
- The 10-minute ceiling ends only the move or travel wait; queued saves keep waiting. An owner that wakes after it may
  still have `SaveName` set by EA's own code inside `SaveOrig` (a Save As), which the mod cannot guard.
- A save destroyed inside EA's own sleep gets no save-lost note (only the mod's waits note it): a note at the claim
  would double the one `SbWait` writes for a nested wait.
- With `separatesave` not armed (no switch, no save guard) `SaveGameSynchronous` is not hooked, so EA's save task
  (`SaveGame(false)` that keeps its name) claims nothing.
- With `separatesave` unarmed, a save destroyed inside EA's own sleep leaves no save-lost note (vanilla leaves none
  either).
- EA's `PassportTaskInfo` and `ControlID` `SaveWhenModalExits` set `SaveName` without asking the owner.

A rename after a save was owed (Save As, Passport): the entry keeps the name it was asked for. That is a file the player
did ask for [inferred: it may be older than the game they now play under the new name; the write does not touch the new
file]. A Passport upload that deletes the old name: not checked.

Known limit (add to the fifth review's): a lost-save note of 1024 characters or more is kept, so every world shows the
same first names.

Unproven: EA's overlay blocks input during the pre-write `Sleep` (so nothing else sets `SaveName` there); format of
`LoadSaveFileInfo.ID` (with or without `.sims3`); quit teardown destroying waiters with `ResetException`, and its order
against `SbReset`.

## 9. Second copy of each re-cloud page (2026-12-28, branch `feature/lot-page-copy-1228`, NOT RUN in game)

`[Clouded] PageCopy=1` (default 1), `native/ts3native/clouded-pagecopy.inl`. Fallback behind it: an older page (lane
`lot-repair-page-1228`, not in this branch).

- After a re-cloud writes a page, and after the first good page check of a (lot, generation) in a session (again after a write
  that failed on the cap, a lock or the disk), a pool thread writes `copy.<lot>.<gen>.pkg` + `.hdr` and
  reads it back. A good copy is never overwritten. Pages are immutable per generation, so the copy is exact.
- The copy counts only with the page's own header, byte for byte; with that header unreadable or gone, only when its CRC is the
  stamp in the lot's paged manifest row (9th column, `born.<ticks>.txt`, never the save). A copy that cannot be opened or read
  is asked for again (5 s apart, 12 times), not written off; only files read whole prove damage.
- The copy keeps the page's last write time and a renewed page takes it back: step 6a (docs/1074) orders pages by it.
- A page that fails its check is replaced by its checked copy (read and checked again every time) for this page-in; the pool
  thread then writes the page again from the copy (not while the page can only not be read, e.g. locked), after giving the damaged bytes a second name (`.damaged`, `.damaged2` .. `.damaged9`; no free name or no
  hard links: the page is left alone).
- A copy still locked after 12 reads (5 s apart) gives -4 and marks the lot bad. The mark is not final [verified, reading]:
  the copy is still read on later page-ins, and a later whole load clears it (`ClBadProve`, then the save guard's op 21);
  across a restart only a load that is not sliced-deferred and not a refill proves it.
- Cap 1 GB of copies per world and game-guid folder; past it no new copy, one log line per session with copies and pages. Prune deletes a
  copy with its page, and copies whose page is gone and whose lot no manifest names. Nothing is deleted to make room.
- Disk use [measured, 5496 test pages]: 1.09 GB of pages, 198 KB average; copies double it.

### 9.1 Pre-mortem

- Page and copy both damaged (failing disk): same outcome as without the copy (refused, lot marked bad, never pruned).
- Renewal races with a prune: the page can reappear unnamed; the next prune removes it.
- Two jobs write one file at once: one fails on the shared `.tmp`, logs "not written", the other stands.
- Cap reached: newer lots have one source only; visible in the log, not to the player.
- `.damaged` files are never deleted and not counted in the cap (one per damage event).
- PageCopy=0 also turns off the use of existing copies.
- A row written without the stamp (older manifest, or rewritten by an older asi): page header lost means the copy is refused.
- A failed `SetFileTime` leaves the write's own time; only the 6a ordering would see it.

### 9.3 Merge with step 6a (`feature/lot-repair-page-1228` at 41dc918ca, `native/ts3native/clouded.cpp`)

- `ClPageState` (3244) reads only the page: it must try the copy (current and older generations) before it reports a page bad,
  so a good copy of the current page always comes before an older page.
- History: `ClHistPageCrc` (799) takes the crc from `page.hdr` only, so an older page whose header is lost is skipped (3273)
  even with a good copy; fall back to `copy.hdr`. A copy is offered only for a (lot, generation, pkg crc) the history names.
- Prune: both branches edit the same block (6a adds the `.ids` delete at 892-894, 6b the copy delete); keep both. The `.ids`
  belongs to the page; a renewal writes the same bytes, so it stays valid.

### 9.2 Static review

[verified, reading the diff] No sim-thread wait: the sim thread only queues jobs; on a damaged page it reads the copy once.
Deletes: copy with its pruned page, and orphan copies under the same live-row and bad-lot rules as pages. `ClNextGenIn`
skips a generation a copy holds. Page bytes are only replaced after the copy passed the full page check and the old bytes
have a second name. No household data or save format is touched. `selftest.exe --clouded` covers over the cap, first
damaged, both damaged, wrong lot, half-written copy, renewal, orphan prune.

### 9.4 Follow-up (branch `bugfix/lot-page-copy-followup-1228`, selftest only, NOT RUN in game)

- A page of another write of this generation (another save's) is refused and never copied or renewed over; the row's own
  copy stands in. `ClNextGenIn` skips a generation any manifest names.
- A locked page, header or copy, or a running copy job, is busy (-8), not damaged or missing. A good page drops the old
  copy verdict. A cached bad worker verdict is read again.
- All nine `.damaged` names taken: `.damaged9` is replaced (replaces the 9.1 and 9 "no free name" rule).
- `OutBegin` answers -8 while a copy job is queued or running, so a late renewal cannot meet the lot's next page.
- Any other failed open of a page is -8 once per page; the second failure is -6 and marks the lot bad.
- A page header that cannot be read proves no stamp match: the full page check runs.
- An unreadable or unparsable manifest is skipped by the generation guard only, logged once per `born.*` listing; the prune
  then keeps all pages.
- The generations the manifests name are cached and parsed again only when the `born.*` listing changes.
- Review findings and their commits: `docs/handoff/lot-page-copy-followup-1228.md`.

## 10. Missing grave: one rule from disk (2026-12-29, branch `bugfix/urn-keep-managed-1229`, NOT RUN in game)

A write over a save that may hold a grave the game no longer has happens only after that file is copied (town move: copied, else renamed) to `.keep-<time>`; if neither works the save takes a new name. Note per save: `<user folder>\ts3native\urnkeep\<name>.sims3.txt`; a missing, unreadable or stale note with a missing urn means copy. Native ops 33-35 (`savewrite.cpp`), managed `SgKeepWrite`. Counter 9581 (shared). On by default. Values and history: `docs/handoff/urn-save-through-1229.md`.

| Case | State left | Grave |
|---|---|---|
| copy fails (disk full, lock) | hold note, old file untouched, new name | kept in old file |
| copy and rename fail (town move) | old file not written; new name; if that write fails too the move goes on unsaved | kept in old file |
| note cannot be written | next write with the urn missing copies again | kept |
| crash after copy | keep file | kept |
| crash after write, before op 35 | stale note, one more copy | kept |

A town move is never blocked: `CloudedTravelHold.cs` `MoveHook` always calls `MoveOrig`; a refused write of the old name is retried under an unused name (`MoveRedo`), where op 34 answers 3 (no old file), so a missing grave alone cannot refuse twice [verified by reading]. That EA's own move save reports a world change, so that the separate save does not use the one redo on an old name, is [inferred].

### Pre-mortem
- A file of the old save held by another program and a full disk: new name fails too, move goes on unsaved with a notice, old save whole.
- Hold note cannot be written and no urn missing at the next save over that file: no copy, grave lost. Two faults; native logs the first.
- Save folder changed after op 35: one more copy per save (disk use), nothing lost [inferred].
- Keep files are never deleted: disk use grows with distinct missing graves.

### Static review
- Every `Written`/trip/move path runs the rule before any early return; op 35 only after a completed non-trip write [verified by reading].
- Refusal (return 11) only with native -1, and only where SaveHook or the move can write a new name; otherwise how=1 [verified by reading].
- No household or selected-Sim test needed: the rule only adds copies and notices, it changes no save data.
