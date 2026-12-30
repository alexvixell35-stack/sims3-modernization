# copy-first-save-1227: review fixes, open steps (2026-12-28)

Rule: never stop the player (warn, copy, repair after). No game, selftest-all, gate-check or push by the builder. src = mods/ts3fixes/src.

## Done 2026-12-28, second builder (stopped at context cap)
- A: 1.67 and EA 1.69 compiled clean at 46d3e0b69 (no change).
- B (506ce2487): queued save fails or throws with a quit/load held: one more try under a new name, notice, then the quit. Both fail: notice, held quit dropped (EA's failed save-and-quit: `SaveGame` false, so no transition; stays in game; read in il-ea169 and il-steam167, QuitToWindowsAndSave and the two quit-to-menu dialogs). Cancelled name dialog = no failure (`sSbCancelled`, set in SeparateSaveHook when EA left SaveName untouched). savebarrier 0 (13/13), saveguard+sepsave 0 (394).
- C (c49232784): `sSbOwnLoad` around Compaction.CompactGo's reload. savebarrier 0 (14/14).
- thwait merge (C:\ts3wt\thwait-save-stack-1228): DisposeSpread.cs changed in the queued task loop inside SbLater, new SbQueued/SbRetry below kSbLaterLost, one condition in SbHold. SbRun and SbOptionsRefused untouched.

## Done 2026-12-28, third builder
- 227c33e2d: EA refusing before the name dialog (IsSaveDisabled, modal window, screen grab; same test in il-ea169 OptionsModel::SaveGameSynchronous) no longer reads as a cancel (`SgSaveRefused`, CloudedSeparateSave.cs). A refusal takes the failed-save path. EA itself stays in the game then (SaveGame false).
- d44ee6ccf: D done (notice once per held quit, `kCloudedSaveQueue` default ON).
- d7b462b74: E done; tests and mutants for D, E and the cancel check; saveguard shape regex follows the new SbLater line.
- savebarrier, saveguard, sepsave pass at d7b462b74.

## Deferred to the next agent
- Not yet run unless a later line says so: full saveaudit, compile 1.67 and EA 1.69 (`TS3_REF_DIR` = game-copy/assemblies or assemblies-ea169 of the main checkout, `TS3_BUILD_DIR`, `node tools/setup/build-fixes.ts`).
- `.keep` notice, Save As sleep in IL, compaction "no details" after a trip home (`:World` suffix), stale texts, papers (PLAN.md, fix ledger, docs/1061).
- Player cancel of EA's disaster or clipboard prompt on a queued save of a loaded town still counts as a failure: one retry (asks again), then stays.

## Earlier handoff
## Done
1. `CloudedSaveGuardCore.Bare` cuts at `:` (`X.sims3:World` after a trip home / Edit Town), `SgSameName` compares both sides bare. Commit 4f8f0017d; mutant killed.
2. `SeparateSaveHook` (all of `ApplySeparateSave`) is installed whenever `sCbSaveHooked`, also with `kCloudedSeparateSave` off. With `Separate` false (EA method missing) a copy that fails at the write now says `kNoCopyNoSave`. saveguard/sepsave pass (426, 394); switch mutant killed.

Noted, not changed:
- `Compaction.CompactGo` passes `LoadFileName` with the `:World` suffix to `GetSaveFileDetails`: compaction fails closed after a trip home. Pre-existing.
- A refused write during `WorldChange` returns silently from `SaveHook`; a town move shows EA's ForceMoveCancel notice, a kGame save while travelling shows none [inferred: EA blocks saving then].

## Open, in this order (commit after each, last line `Assisted with AI`)
0. saveaudit: full run had one FAIL (mutant failed-copy-silent hit the comment); anchor fixed and that mutant killed by hand (exit 8). Rerun `node tools/selftest/saveaudit/run.ts` once (about 10 min, run in background) before handing on.
3. MAJOR. src/DisposeSpread.cs:202-209: a queued save fails, the notice fires, and the held quit or load runs at once: progress lost unwarned. When a queued save throws or returns false and a quit/load is held, try once more under a new name (existing separate-name path), then let the quit go. If that fails too, do what EA's own save-and-quit does on a failed save; read it in the IL of 1.67 and 1.69 and say what it is. Either way the player's next quit goes straight through. No dialog of ours.
4. MINOR, all:
   - cancelling the name dialog of a queued Save As must not say the save did not happen, and is no failure for step 3;
   - copy and new-name write both fail (disk full): show a notice (CloudedSeparateSave.cs ~182-200; check `name == null`/`kSepFailed` paths cover `fresh == null`);
   - a held quit shows a short notice that the game quits after the save;
   - compaction's own reload (Compaction.cs:226) must not be held;
   - the queue and the quit hold get their own switch, default ON, by the lane's conventions;
   - `.keep` copies (native savewrite.cpp:579): never delete one automatically. Once per session tell the count, total size and folder when past 2 GB. Use an existing native file-size op; if a native change is needed, report it instead;
   - stale texts: Instantiator.cs:1107, CloudedSeparateSave.cs:36 area (both still say a save is refused / separate save not possible; say also that `kCloudedSeparateSave` off changes nothing while the save guard is armed), PLAN.md separate-save row, docs/index.md 1061 line, stray section sign on the section-236 line; unused `kKeepRefused` (also in the saveaudit stub).
5. Check in IL whether the `SbWait("save as")` sleep in EA's Save As task (CloudedSeparateSave.cs ~74) can be written into a save (saves write stacks of only Sim, OneShotFunction, AlarmOneShot tasks: LoadSaveManager.SaveObjectStack, GetProxy). If it can, move the wait.
6. Papers: fix-ledger rows for the quit/load hold and copy-now commits, PLAN.md, docs/1061, this file. Commit 1e3c188d7 lacks `Assisted with AI`: reword only if no file (builds.json, ledger, docs) names it or a later commit of the branch, else leave and say so.

Then compile 1.67 and EA 1.69, run savebarrier, saveguard, sepsave (in saveguard/run.ts), saveaudit with new cases and mutants for 3. Do not touch CloudedTravelHold.cs (lane C:\ts3wt\thwait-save-stack-1228).

Untracked `.scratch_edit*.py` in the worktree root predate this run; a hook blocks deleting them. Scratch of this run: C:\ts3wt\scratch-cfs (mut.py runs one `// mutant:` line).

- saveaudit full run at d7b462b74: no FAIL or survived line in C:\ts3wt\scratch-cfs\sa.log. Compile 1.67 / EA 1.69: still open.

## Fourth builder (2026-12-28, stopped at context cap)
- Done: 1.67 and EA 1.69 compile. They failed at c7073037c: `Gameflow` is ambiguous; `IsSaveDisabled` is on `Sims3.Gameplay.Gameflow`, the stubs had it on `SimIFace` (1c6042cad). saveguard + sepsave pass (400 checks).
- Done: compaction after a trip home cuts the `:World` suffix (fb4e7df4f). Both versions compile after it. Not run in game.
- Save As sleep: no code. `SaveGame(false)` runs SaveGameSynchronous in `OneShotFunctionWithParams`, which extends `OneShotFunctionTask`, not `OneShotFunction` [verified in 1.69 IL], so the frame is not on a saved stack (the thwait lane's SAVE ROOTS audit [its claim], allow line in 3f9ef24fb for `SeparateSaveHook::SaveHook`). `sThAsleep` would not help: the save we wait for is already running. At the merge, run waitinglocals for the `SbWait("save as")` path through `SaveExistsHook`/`SgBeforeDelete` (not run here).
- `.keep` notice: NOT built. No managed file-size op exists, so it needs a native change: a new op returning `SwBytes(<save>.sims3.keep-*) >> 20` (savewrite.cpp:581) plus a count, then one managed notification per session past 2048 MB with count, size and folder. Never delete a copy.

## Still open
1. Stale texts: Instantiator.cs:1107 and CloudedSeparateSave.cs:36 comments (still say refused / not possible; `kCloudedSeparateSave` off changes nothing while the save guard is armed), PLAN.md separate-save row (~6066), docs/index.md 1061 line, unused `kKeepRefused` (CloudedSaveGuardCore.cs:402 and the stub in tools/selftest/saveaudit/run.ts:549). The stray section sign was not found.
2. Papers: docs/1061 sections 1 to 5 still describe "refused"; rewrite for copy-first with pre-mortem and static review; fix-ledger rows for the quit/load hold, copy-now, Gameflow and compaction commits; queue notes; builds.json only if packages are pinned.
3. saveaudit full run and fixes-require / check-docs-code at the final head (results of this run below).
- Final head: 1.67 and EA 1.69 compile 0; savebarrier 0 (16/16 mutants), saveguard+sepsave 0, check-docs-code 0; tools/harness/fixes-require.ts: see report. saveaudit NOT rerun after 1c6042cad / fb4e7df4f.

## Papers agent (2026-12-28)
Done: fixes-require 0 (its failure was the lane's own: base has no separate-save repros), check-docs-code 0; docs/1061, PLAN.md, index, seven ledger rows (the review-fix commits need their own). No builds.json row (no queue pins a copy-first package), no new agent command. Not run: saveaudit, waitinglocals (stopped, mods/ under edit).

Stale code texts and notices, not edited (CGC = CloudedSaveGuardCore.cs):
- Comments: CloudedSeparateSave.cs:36 and Instantiator.cs:1107 (refused, `SepFilled`, which no longer exists). CloudedSaveGuard.cs:363 (24 December rule wording).
- Log: CloudedSaveLoad.cs ~890 "(save refused: EA keeps the old file; ...)".
- Notices: `SepOutNotice`, `OutNotice` ("Not saved ... Save again") unreachable for a lot that is out [inferred], `OutNotice` also promises the old flow; `SepDoneNotice` and `kKeepRefused` have no caller; `kNoCopyNoSave` still refuses (EA method missing); `MoveNotice` still holds a trip or move once, against "warn, don't interrupt".
- Still true: `kBusyNotice`, `SepKeptNotice`, `CopyNotice`, `CopyNewNameNotice`, `kSepFailed`, `kKeepFailed`, `OutWritten`.

Live tests. Exists: queue `ea-separate-save-1227` (repros `separate-save-armed-sv`, `-disarmed-sv`: stale, old refusals, package of the old branch) and repro `clouded-save-refused-sv` (not checked against copy-first). Missing, proposed, not built (test-only agent fault switches, New Sunset Valley, own save names):
1. `copy-first-lot-out-sv`: one lot out, save; a `.keep-` copy exists byte-equal to the old file, the save is written, lot retried.
2. `queued-save-fail-quit-sv`: two saves, fail the queued write once, quit and save; new-name file exists, game quits.
3. `queued-save-fail-both-sv`: fail both writes, quit; game stays in world, old file byte-equal, notice logged.
4. `save-refused-ea-sv`: quit held, `IsSaveDisabled` on; same outcome as 3.
5. `save-cancel-dialog-sv`: queued Save As, cancel; no failure notice, no retry.
6. `disk-full-sv`: copy and write both fail; `kSepFailed`, old file byte-equal.

## Code after review 2

Head of code: 8640e065e. Fixed: cancel test on the name before the call (b59cb6cfe), `mUIDisableSave` counts as refused (06aae43a2), compaction waits for a running or queued save (22c8e0251), quit-hook log line (41e68fe4c), cancel mark per task (8640e065e).

Name dialog truth table, EA `OptionsModel.SaveGameSynchronous`, IL of 1.67 and EA 1.69 identical [verified]:

| SaveName | forceSaveAs | EA | not saved means |
|---|---|---|---|
| set | no | no dialog, `set_SaveName` with the same string | failure |
| empty | any | dialog; cancelled leaves SaveName, accepted sets a new string | cancel only if cancelled |
| set | yes | dialog, same | cancel only if cancelled |
| any | any | refused at entry (IsSaveDisabled, modal window, screen grab, mUIDisableSave) | failure |

A cancel of EA's clipboard or disaster question (before the name) reads as a failure.

Open:
- World transitions beyond the five hooked ones (Edit Town above all) are NOT analysed. EA 1.69 call counts in GameplaySystems IL only: TransitionToEditTown 3, PlayFlow 4, GameStateToInWorld 9, LoadMovingSave 1, StartupApp 1, QuitTask 1, ReturnState 3. Which of them destroy a queued save task is unknown; nothing new hooked.
- `waitinglocals` (1.67) exit 1: `SeparateSaveHook::SaveHook` local `SaveRun`, and the `SbLater` closure's `this`. Both were in the code at 5f3cd8be5 [inferred: not rerun there]. Needs a fix or a proof in `waiting-hooks.txt`.
- Full saveaudit not run (context limit).
- Mutant lines added for findings 1 and 2 not run (saveguard mutants run at the fold). Finding 3 and 5a mutants run in savebarrier: killed.
- Exit codes: compile 1.67 0, EA 1.69 0, savebarrier 0 (17/17 queued-save mutants), saveguard+sepsave 0, compaction 0.
- Scratch files `.scratch_*` in the worktree root are untracked and left (delete was blocked by a hook).

## Fifth builder (2026-12-28, stopped at context limit)
- waitinglocals: cherry-picked 3f9ef24fb and 7c346e72a; exit 0 (with TS3_GAME_COPY) before the hold change. Both frames (SeparateSaveHook::SaveHook local, SbLater closure) exist in the source at 5f3cd8be5. Allow proofs are the SAVE ROOTS lines of waiting-hooks.txt (no caller is a saved stack; docs/1016 hook-frame fault needs a saved frame).
- MoveNotice: a stuck lot, failed check, throwing or dead hold and a caller that cannot wait now warn and go. Only the urn check (sThWhy, UrnTripNotice / UrnHomeNotice) still holds: open, it needs proof that the full copy is armed for parked urns before it may go. travelhold 0, saveguard+sepsave 0. saveaudit (stubs edited) and waitinglocals NOT rerun after it, 1.67 and EA 1.69 NOT rebuilt.
- thwait lane (C:\ts3wt\thwait-save-stack-1228) edits the same ThWait lines: its hold ceiling cancels the trip as stuck. At merge, that path must go too.
- mods/ts3fixes/src/CheckLiveMap.cs is modified in the worktree and uncommitted; not from this builder, left alone.

Still open, in order: kNoCopyNoSave (CloudedSaveGuard.cs, the two SgSay sites: only when Separate is false; make it save and warn unless the save would be unloadable); world-transition table (TransitionToEditTown, PlayFlow, GameStateToInWorld, LoadMovingSave, StartupApp, QuitTask, ReturnState); own saves against IsSaveDisabled while a trip is held; unused notices and stale comments (list above), .scratch_* files; compaction and saveaudit selftests, mutants of b59cb6cfe and 06aae43a2; both builds.

## Sixth builder (2026-12-28, stopped at context cap)
- Done, compiles 1.67 and EA 1.69 (exit 0), tests NOT run: the urn check no longer holds a trip (`BuTripRefuse` returns false after `BuLastTry`; the travel write arms the copy, `SgKeepWrite` `Carry(12)`, and warns with `KeepNotice` when it cannot). `sThWhy`, `sThLast`, `UrnTripNotice`, `UrnHomeNotice`, `kNoCopyNoSave`, `kKeepRefused`, `SepDoneNotice` removed. With `Separate` false `SgKeepWrite` never arms strict and never returns 11: copy now if possible, else write and warn.
- "Cannot be loaded": none of the guard's damage cases (lot out, short, no scripts, urn) gives an unloadable save, so there is no refusal left in that path [inferred].
- OPEN 1: with `Separate` false `SgRefuse` still refuses earlier (lot out once, lot without scripts, urn in a game save), because `Written` is false. Proposed: `Written` also true for `!Separate && kind != kHold` (check `GoneTold` wording and SaveGuardTest defaults).
- OPEN 2: fix tests for the new behaviour: saveaudit run.ts (lines ~319-325, 361-364, 414, 420-460 urn hold cases, 486-520 board, 586 mutant `failed-copy-silent`), travelhold/run.ts 33-40, SaveGuardTest.cs 929-940. Add cases for both points. Then travelhold, saveguard+sepsave, savebarrier, compaction, waitinglocals, saveaudit, mutants of b59cb6cfe, 06aae43a2 and this change.
- OPEN 3: stale comments CloudedSeparateSave.cs:36, Instantiator.cs:1107, CloudedSaveGuard.cs:363 and the log text CloudedSaveLoad.cs ~887. Counter 9688 is now unused.
- OPEN 4: no in-game repair of a left-out urn: the `.keep-` copy and the logged ids are what there is.
- `CheckLiveMap.cs` is no longer modified (tracked tree clean at start of this run).

## Seventh builder (2026-12-28, stopped at context limit)
- OPEN 1 of the sixth builder does NOT hold [verified by reading]: the only write path runs `SgWriteJudge` (CloudedSaveBarrier.cs:497-501) with `sSgWrite` true, so SgRefuse / SgOutRefuse / BuSaveRefuse refuse nothing (CloudedSaveGuard.cs:377, 438, 913; CloudedBornUrn.cs:357), and their results are discarded. Only SaveGuardTest calls them outside a write. No code change. Do not widen `Written` (would flip `ownMove` and the copy-now path).
- Fixed: 0b0d5a17d had dropped both `sThLast` assignments, so the last round of the trip home no longer loaded beside. travelhold exit 0.
- Four stale comment/log texts done (d1e8f4df6). queue.ts:2409/2432 fixtures and the log at CloudedSaveGuard.cs ~919 still say "save refused" / "refused before".
- saveguard exit 1: does not compile, SaveGuardTest.cs:938 uses the removed `kNoCopyNoSave` (also lines ~866-940 expect refusals: no copy means written and warned). Next: update, then sepsave, savebarrier, compaction, waitinglocals, saveaudit, new cases, mutants (b59cb6cfe, 06aae43a2, urn), 1.67 + EA 1.69 builds.
- Urn answer [inferred from code, BuTripRefuse CloudedBornUrn.cs:376-398]: a parked urn that does not attach is not in the travel save; it is detached again (`BuSaveDetach`), and the trip goes. What holds it is the `.keep-` copy of the old save (`SgKeepWrite` Carry(12)) and the logged ids. Whether the parked record survives the trip or a reload was NOT checked: next agent must, before calling it safe.
- Not checked: manifest arm is `strict = !Written` (CloudedSaveManifest.cs:34), so native can still fail a game save whose lot list cannot be written, also with no SaveHook.

## Test agent (2026-12-28, stopped at context cap)
- Done: point 1 (commit 8984f900e): saveguard 427/427, sepsave 403, exit 0. Changed only Separate = false expectations (written and warned; copy-armed cases told of the copy). travelhold 17/17 + 23 shape checks, exit 0.
- Open, saveaudit (WIP commit, run fails): bu-attach updated (hold never refused; new check 26 so mutant proxy-skipped is killed; trip-goes replaced by trip-holds). Not rerun since check 26.
- Open, bu-lasttry in saveaudit/run.ts: BuTripRefuse now always returns false and sets no sThWhy. Update `!Out()` / `sThWhy != "trip 1"` / `!BuTripRefuse()` expectations (returns 10+k, 72+k, 9, 40, 110); drop or replace mutant `every-round` (anchor `if (!sThBack || sThLast) try` gone), check `own-holds-trip` and `out-blocked` (`held++` gone). Then the later saveaudit sections (kNoCopyNoSave stubs at lines ~548 and ~586, not looked at).
- Open, point 3 (three new cases, saveguard fits: real SgKeepWrite): parked urn trip goes with copy and warning (sSgKeepUrn + KeepNotice; CloudedBornUrn.cs itself must not change); copy impossible, goes and warns; save with a lot out written with the copy.
- Open, point 4: sepsave done with saveguard; savebarrier, compaction, waitinglocals, saveaudit not run; builds 1.67 and EA 1.69 not run.
- Finding: none so far. No product code changed. No background runs alive.

## Urn repair agent (2026-12-28, stopped at context cap)
- Done: points 1-3 committed (link before field copy; no urn refusal, linked urn skipped, `sBuAsked` removed; lot in with urn not back is a short lot). Not compiled for 1.67 / EA 1.69.
- saveaudit (WIP): bu-attach, bu-lasttry, th-board expectations updated; last run stops at `keep-travel`, mutant `failed-copy-silent` anchors the removed `kNoCopyNoSave` line: drop it and checks 8/9 (`Separate`, `said.Contains("N")`), and the `kNoCopyNoSave` stub (also in the `bu-copy` area). Sections before it were not re-run for FAIL lines after the last edit: read the whole log.
- Not done: three new SaveGuardTest cases (parked urn trip: copy + warning; copy impossible: goes and warns; save with a lot out: written with copy); a case for point 3 plus `// mutant:` lines in CloudedSaveGuard.cs header for point 3 (none added). Points 1 and 2 have saveaudit mutants `link-after-copy`, `holds-warned` (both killed).
- Not run: saveguard, travelhold, sepsave, savebarrier, compaction, waitinglocals, builds 1.67 and EA 1.69.
- Finding 1: since the link now comes first, any loaded urn gets its Sim, so the destroy of broken NPC urns (Rodney 12-24) is practically unreachable (link is a plain assignment) [inferred]. saveaudit fakes a throwing link to keep covering it.
- Finding 2: `BuTripRefuse` runs `BuLastTry` on every round of the trip home (the `sThLast` gate is gone), so 9694/9695 can count once per round [inferred].

## Compile and audit agent (2026-12-28, stopped at context cap)
- Done: 1.67 and EA 1.69 compile (no code fix needed; EA 1.69 needs an absolute TS3_REF_DIR). saveaudit re-anchored and green (0 FAIL). Point 3: 9692/9694/9695 and their log lines once per trip home (`sThCounted`, cleared in ThHomeHold); no per-round player notice for urns was found. travelhold 17/17.
- Open (point 4): SaveGuardTest case for SgGraves (lot in, `Graves`+`Stuck`, then SgRefuse + SgKeepWrite: copy and warning; `Rows` empty = lot in) and a `// mutant:` line in CloudedSaveGuard.cs header for `if (left && isIn && ...) sSgShort.Add(...)`; three cases: trip with parked urn (`sSgKeepUrn.Add(77)`, `SgKeepWrite(true, ...)`), copy impossible (`CloudedIc.Armed = 0`, `Went` + `Warned`), save with a lot out (`OutLot()`, `WriteTried`, `SgKeepWrite`). Put them at the end of `RuleCases()`.
- Not run (point 5): saveguard, sepsave, savebarrier, compaction, waitinglocals. Point 3 mutants are in saveaudit (both killed).

## Queued save and trip overlap (2026-12-28, stopped at context limit)
- Point 1: `TransitionToLoadMovingSave` hooked (QuitSaveHook.MovingHook) and `EditHook` holds with `SbHold` while a save is queued; a failed queued save restores the Edit Town button. No direct write: the save is queued because another one is running, and a sleeping frame of ours would be saved into it. EA allows a save at the move path: `PlayFlowState.OnModelInitComplete` clears `WorldMoveRequested` [verified, EA 1.69 IL; that it runs before the button click is inferred].
- Point 2: `SbRun` wraps `write` for saves not `mustWrite`, not a town move and allowed when asked: covers own wait, redo and `SbOver`. Saving off at the write = return 11 (EA's own save error), notice, `sSbOwed`; `SbOweStep` (CbStep) writes it when allowed. A quit or reload while owed warns.
- Point 3: `CpTripAsked` (`PlayerMadeTravelRequest` or `WorldMoveRequested`), in the state test and before the reload.
- Run: savebarrier, compaction, travelhold, saveaudit exit 0; 1.67 and EA 1.69 compile. Point 2 and 3 checks are source-shape checks, not behaviour. `// mutant:` line only for points 2 and 3 (point 1 has in-runner mutants for the move hook, a shape check for Edit Town). saveguard and waitinglocals exit 0 after the commit; sepsave has no run.ts of its own (not run separately).
- Open: owed Save As retries the model's current `SaveName` (whether EA reverts it after a failed save not checked); who else calls `TransitionToGameStateReloadWorld` (a trip through it would drop the owed save, with a warning) not checked; CheckLiveMap has no entry for the new hook; owed save not tried in game.

## Postponed save names (2026-12-28, stopped at context limit)
- SaveName at the retry is not proven to be the asked name: EA 1.69 `SaveGameSynchronous` does not restore `mSaveName` after a failed save (only `set_SaveName` call is the Save As dialog's) [verified IL], but the main menu, soak test, a later Save As and `SbRetry` all set it, and nothing proves it survives a trip. So the queued save (`sSbLaterWant`) and the owed save (`sSbOwedName`) keep the asked name, set it for the write and restore after. Save As asked behind a running save still picks its own name; the owed retry opens no dialog (the name was already chosen).
- Found and fixed with it: queued and owed saves called `SaveGame(synchronous: false, ...)`, which only starts an EA task and returns true. A held quit fired without waiting and a failure was never seen. Both are synchronous now [verified IL; not tried in game].
- `TransitionToGameStateReloadWorld`: only EA caller in the script DLLs is the private `InWorldState.ReloadLastWorld`, with no IL caller; ours are compaction (guarded by `CpTripAsked`) and ts3agent. A normal trip does not use it [verified IL]. No change.
- CheckLiveMap: `check-live-map.ts --check` exit 0; the map is per hook class and `QuitSaveHook` is already listed with 0 required swaps, the same for all six quit hooks. Nothing added.
- Open (point 4): SgGraves behaviour test with mutant; trip with a parked urn (copy and warning); copy impossible (goes, warns); save with a lot out written with the copy. The recheck at the write now has a behaviour case (savebarrier).

## Third review fixes (2026-12-28, stopped at context cap)
- 1: `SbWait`'s ResetException calls `SbDestroyed`: with a trip asked or running, owed under the name the wait began with; town move not owed; a Save As with no name yet only shows the lost notice. After the trip it is written in the destination world: `SaveGameSynchronous` passes `HasTravelData` to `LoadSaveManager.SaveGame` and our call forces `SaveName` [verified, EA 1.69 IL], so it is what a normal save there does; the trip's save writes only the working copy (source comment, inferred). Not tried in game; Save As on vacation not checked.
- 2: `SbOweStep` also waits on `SgSaveRefused` and `IsTravelling`.
- 3: parked urn skipped only when `!p.Failed` (saveaudit bu-attach updated).
- 4: `SbOweDrop` in `SbReset`, not while `IsTravelling` (cleared in `PostTravelingFixUp` [verified IL]; that our world-load `ScReset` runs before it is inferred) or `sSbOwnLoad`; the lost notice shows in the next world.
- 5: `SbHeldStep` (CbStep): held quit goes with a warning after 600 s (`kSbOverMs`) or when the queued task is gone. No progress signal, so the ceiling is flat. OPEN: whether EA's native save writes a temporary file first was not checked: a quit during a hung write may damage the last save.
- 6: the synchronous saves run only inside our own LoopTasks (`SbNamed`, `SbRetry`, `SbOweStep`), which may yield [inferred from the call sites].
- 7: behaviour cases and `// mutant:` lines for 1, 2, 4, 5 in savebarrier.
- Run: savebarrier, saveguard, saveaudit, compaction, travelhold exit 0; 1.67 and EA 1.69 compile. waitinglocals exit 0 (TS3_REF_DIR = 1.67 assemblies).

## Last tests and papers (2026-12-28)
- Done: four SaveGuardTest cases plus one `// mutant:` line (killed by hand); saveguard and saveaudit exit 0 (4f73d8dd6). Papers (f1041a2dd). Fourth review pending.

### Live repros needed (list only, none built, NOT RUN)
Agent pieces that exist [read in mods/ts3agent]: `save_game`, `save_watch` (`SaveGame(true,true,save_as)`), `travel_vacation`, `travel_home`, `et_move_lot`, `main_menu` (`TransitionToLeaveInWorld`, hooked), `quit_game` (`TransitionToGameStateQuitNoCheck`, hooked), `dialog_expect`, `save_hash`, `save_check`, and the mod ops `saveguard-fail` / `saveguard-half`.

| Repro | Reuse | Missing |
|---|---|---|
| `copy-first-lot-out-sv` | steps of `clouded-save-refused-sv` (expect written, not refused) | check that `.keep-` equals the old file |
| `queued-save-fail-quit-sv` | `quit_game`, `save_game` | two saves without waiting for the first; test-only write fault for the queued save |
| `queued-save-fail-both-sv` | same | fault failing both writes |
| `save-refused-ea-sv` | `quit_game` | test-only `IsSaveDisabled` switch |
| `save-cancel-dialog-sv` | `dialog_expect` | queued Save As that opens the dialog; cancel answer not checked |
| `disk-full-sv` | none | copy and write fault |
| save asked, trip at once | `travel-hold-roundtrip-bp` steps, `save_watch` | a save that returns before it ends, then `travel_vacation` (whether `save_watch` blocks: not checked) |
| Save As postponed by a trip | `save_watch` with a name, `travel_vacation` | same, plus file name check after arrival |
| Edit another town with a waiting save | `lothook-edit-town` (enter/exit only) | step that presses Edit another town, and return to old town (`TransitionToLoadMovingSave`) |
| Quit with a waiting save | `quit_game`, `main_menu` | the two-saves step above |

Queue `ea-separate-save-1227` must change before any run: `gateBranch` to `bugfix/copy-first-save-1227`; package, asi and ini to a registered build of this head; repros `separate-save-armed-sv`/`-disarmed-sv` expect "written with copy" or a new name, not refusal; drop the `Not saved:` regexCases and add the copy-first notice lines; remove the DO NOT RUN note.

## Save As replace and owed save (2026-12-28, stopped at context cap)
- Points 1 and 2 of the brief coded: `SbQueueSave(kind, saveAs)` used by `SbOptionsRefused` and `SeparateSaveHook`; "owed running" = task `sSbOweTask`, `SbPending()` used by `SbHold`, `SbHeldStep`, `SbLater`, `CpSaveWaiting`; `SbOweDrop` tells a running owed save as lost.
- Open for 1 and 2: behaviour cases (destroyed waiting Save As through `SbOptionsRefused`; quit while the owed save runs) and their entries in `run.ts` mutant lists (the `// mutant:` source lines are there); suites saveguard, saveaudit, compaction, travelhold, waitinglocals; builds 1.67 and EA 1.69. Only savebarrier was run.
- Point 3 not coded. Plan: `SaveExistsHook` marks task id + name when it returns "there"; `DeleteHook.Hook` (only that task and name, only with `CbLive()`) calls `KeepFrom` + a new `Carry(23)` next to op 19 in `clouded-carry.inl`: in `savewrite.cpp` move an older `<name>.sims3.backup` aside, `SwRename` the save to `.backup`, then remove the old one (restore it on failure); on success return true without `Orig`; else op 19 copy, else warn, then `Orig`. Clear the mark when `SeparateSaveHook` ends; save failed: notice names `.backup`. Unverified: EA ignores `DeleteSaveFile`'s result and leaves `.backup` alone when the target is gone. `LiveExistsHook` / `PassportExistsHook` delete with no `.backup` too: not in the brief.
- Point 4 not coded. Plan: `Carry(24)` write / query / delete a marker `ts3native\save-lost.txt` (path as `SwKeepNow`), written in `SbHeldStep`, checked once per world from the `CbStep` path (flag reset in `SbReset`), deleted after `SgNotice(kSbLaterLost)`.
- Point 6 (other papers) open. `.scratch_*` files in the worktree are untracked leftovers.

## Behaviour cases, builds, point 3 check (2026-12-28, stopped at context budget)
- Points 1 and 2 done: behaviour cases in `savebarrier/run.ts` (destroyed waiting Save As through `SbOptionsRefused`; quit while the owed save is about to run) and three new mutants, all killed (in-runner; queued save 35/35, save overlap 33/33).
- saveguard needed two test fixes (SepSave stub `SbQueueSave`, source shape `SbOptionsRefused(forceSaveAs)`). savebarrier, saveguard, saveaudit, compaction, travelhold, waitinglocals exit 0. 1.67 and EA 1.69 compile; `build-fixes.ts` runs `refs-resolve-check` against the default (1.67) assemblies even when `TS3_REF_DIR` is EA 1.69.
- Point 3, first check: every script caller of `GameUtils.DeleteSaveFile` in EA 1.69 IL that can replace a save drops the result (`pop`): `SaveGameSynchronous`, both `SaveAndEnd`, `Startup` [verified]. Only `MainMenu.AreYouSureYouWantToDeleteTask` (UI.il, the player's menu delete) uses it: never mark that path, it stays a real delete.
- EA leaves `.backup` alone when the target is gone: the native backup step (0xAB134E) runs only if the target's `<world>.nhd` exists (comment in `native/ts3native/savewrite.cpp`, not re-disassembled here) [inferred for a renamed-away target].
- Risk for the plan: if the new write fails after it wrote its `.nhd`, the next save deletes `.backup` (then the player's old save) and copies the partial one. So `.backup` alone is not a safe last source: keep the `KeepFrom` copy made before the rename, and name that copy in the failure notice.
- Point 3 code not started (plan in the section above). No `.scratch_*` or `build/` file is committed.

## Lost-save note, point 4 (2026-12-28)
- Done: a held quit or load that goes ahead without its save (600 s ceiling, task gone, owed save dropped by a quit or load) writes the save's name to `ts3native\save-lost.txt` (UTF-16, one name per line); `SbOweStep` reads it once per world, names all saves in one notice, deletes it. Native `Carry` op 24 (`SwLost`, savewrite.cpp); no new internal call. Missing, unreadable or older native: nothing happens. Op 23 is left for the Save As lane.
- Point 3 (Save As replace keeps the old save) moved to lane `bugfix/saveas-keep-old-1228`; the plan above is its starting point. Not built here.
- Not tested: the native file read and write (only the managed side has behaviour cases, over a stub), the notice in game. Fifth review pending.
- At 5f6e4342d: six suites exit 0, 1.67 and EA 1.69 compile. Native build.cmd stopped once on the p5b-test.h:466 timing assert (adm2 < adm1); rerun of the built selftest.exe: `selftest ok`, exit 0. The build.cmd steps after selftest.exe did not run.

## Fifth review fixes, native test (2026-12-28, stopped at context cap)
- 1 confirmed by reading [verified]: `sSbUnnamed` was one static across the wait's yields; a second `SbQueueSave` cleared it. Now a parameter (`SbQueueSave` / `SbWait` / `SbDestroyed`). Two-waiter case added in savebarrier.
- 2: `SbLater` resets a dead `sSbOweTask`. 3: a waiting Save As is noted as "" (told as "a new game"; next to other names that line is skipped). 4: `SgNotice` returns bool, the note is deleted only if shown. 5: known limit in docs/1061.
- savebarrier (43/43 queued-save mutants), saveguard, saveaudit, compaction, travelhold, waitinglocals exit 0 (415d2dbca). Not rebuilt for 1.67 / EA 1.69 after these fixes.
- Native build.cmd (out-copyfirst-1227, log .scratch_nat.txt) compiled and was still running its selftest at handoff: check the log ends with "built"; the test below is not proven until then.
- Native op 24 test in clouded-test.h (two non-ASCII names, missing folder, held file, long name, oversized file), `// mutant:` lines in savewrite.cpp with source rules in saveaudit; native mutants not run. Read found: a note over 2048 bytes is read only to 1024 characters, then deleted whole.
- Open (not in the review): `SgBeforeDelete`'s `SbWait("save as")` (CloudedSeparateSave.cs:76) is also a Save As wait and passes unnamed=false; which name `SaveName` holds there was not checked.
- Open: no builds.json row and no version bump for op 24 (managed code treats an older native as "nothing happens").
- Open: live repros (none built), PLAN.md / ledger row for 415d2dbca.

## Step 4 close-out, part 1 (2026-12-28, stopped at context cap)
- Done: `SbWait("save as")` (CloudedSeparateSave.cs `SgBeforeDelete`) had the current-name fault. EA 1.69 `SaveGameSynchronous` asks `SaveFileNameExists` (IL_028e) and deletes (IL_02b4) before `set_SaveName` (IL_02e8) [verified]. Now `unnamed = true`: lost notice, nothing owed. Source-shape check in savebarrier/run.ts; savebarrier exit 0, 43/43.
- Other callers: `SbOptionsRefused` and `SeparateSaveHook` pass `forceSaveAs`; the `SbRun` waits run inside the write, after `set_SaveName` [verified order; no yield in between inferred].
- OPEN, same fault class [inferred, not fixed]: `SbOver` calls `SbQueue(kind)` while the newer save runs, so `SbAsked()` there is the newer save's name; a trip then owes that name, not ours. Fix: read the name once at `SbRun` entry and hand it through `SbOver` to the wait.
- OPEN: brief steps 2 (lost-save note over 2048 bytes), 3 (native op 24: `.scratch_nat.txt` did not end with `built` when last read; check whether that build is still alive before another), 4 (builds 1.67 and EA 1.69, six suites; only savebarrier rerun), 5 (papers).

## One request record (2026-12-28, stopped at context limit: design only)
- Done: design in docs/1061 section 7 (write condition read in EA 1.69 IL, known limit added). No code, no tests, no suites run, no mutants.
- Left, in order:
  1. Tests first: overlap table in `tools/selftest/savebarrier/run.ts` `laterRun` (the embedded C# over `DisposeSpread.cs` + the owed text; `SbWait` is stubbed there). Rows: menu save, Save As, own save, trip, quit, two and three at once; assert files written and every unwritten save told. Findings 1 (second owe overwrites the first), 2 (capture during a temporary name) and 3 (`SbRun` record from `SaveName`, not `info.ID`; that one belongs in `SaveOverlapTest.cs`, stubs `SbOwe`/`SbAsked`/`SbDestroyed` at lines 76-79) must fail first.
  2. Code per section 7: `CloudedSaveBarrier.cs` (`SbOwe`, `SbAsked`, `SbDestroyed`, `SbOweDrop`, `SbOweStep`, `SbWait`, `SbRun` line 404 wrapper), `DisposeSpread.cs` (`SbLater` .. `SbHold`, statics 281-285), `CloudedSeparateSave.cs` captures. Delete the four statics; `Compaction.cs` uses `SbPending()`.
  3. `run.ts` shape checks and mutant anchors (`laterMut`, `oweMut`, `oweShape`, the `SbWait("save as"...)` regex) and the `// mutant:` lines follow the new text; saveguard has a source shape and a `SbQueueSave` stub.
  4. savebarrier, saveguard, saveaudit, compaction, travelhold, waitinglocals; compile 1.67 and EA 1.69.
- Findings 1 to 6: all still open in code (6: text added in docs/1061).

## One request record, step a only (2026-12-28, WIP, stopped at context budget)
- Done: failing rows. No product code changed. savebarrier exits 1 on purpose until step b.
  - `run.ts` (top of laterRun Main): "two owed saves" wrote `b.sims3`, want `a.sims3,b.sims3`; "asked while a temporary name is in SaveName" wrote `a.sims3,a.sims3`, want `a.sims3,mine.sims3`. See them with `build/selftest/sblater.exe` (run.ts hides its output and runs SaveOverlapTest first).
  - `SaveOverlapTest.cs`: "destroyed wait owes info.ID" fails (got the late SaveName). New `sLate` = SaveName at SbRun entry.
  - run.ts mutants still 45/45 killed; those kills mean nothing while the base run fails.
- Step b, as worked out (not written):
  - Record `SbReq { Name, SaveAs, bool Owed }`, list `sSbList`, `sSbTask` (the one worker), `sSbNow` (record being written), `sSbReal`. Removes `sSbLater`, `sSbLaterAgain/Name/As/Want`, `sSbOwed`, `sSbOwedName`, `sSbOweTask`.
  - `SbFile(n)`: null/empty stays null, else append `.sims3` if missing (only normalisation; add a row for both forms). `SbTarget(useSaveName)`: `sSbReal ?? SbAsked()`, or `GetCurrentSaveGameInfo().ID` over it when useSaveName is false; then SbFile. Test harnesses need a LoadSaveManager stub.
  - `SbRun`: `asked = SbFile(name)` (name = sCnAsked = info.ID). `SbOwe(kind, name)`; null name = do not write, tell.
  - `SbQueueSave(kind, useSaveName, saveAs)` and `SbOptionsRefused(useSaveName, saveAs)` pass `SbTarget(useSaveName)` into SbWait before the yield.
  - Worker: take the first record with `!Owed || !SbSaveOff() && !SgSaveRefused`; `while (SbBusy()) Sleep` BEFORE setting SaveName (so its nested save captures its own file); skip if replaced meanwhile; write with `m.SaveGame(true, true, false)` (`(true, false, true)` for SaveAs with no name) through `IOptionsModel` (a cast to DisposeSaveHook would throw in game); remove by reference, told only if it was still listed. `SbRetry` takes `old` from the record.
  - `SbOweDrop` and `SbHold` (no worker) must note and clear EVERY entry, else one is written into the next town. Ceiling (`SbHeldStep`) removes and notes only `sSbNow ?? first`.
  - laterRun's `SbWait` stub passes the fixed "cur.sims3": give it `string asked = null` and pass `asked ?? SbAsked()`. The harness Simulator needs a Sleep that clears `busy`.
- Unproven: `.sims3` on `LoadSaveFileInfo.ID` (CloudedSaveGuardCore.TripSave and a ClearNpc.cs comment say it has it [inferred]); the section 7 items.

## One request record, step b (2026-12-28)
- Done: `SbReq` list (`sSbList`), one worker (`SbWork`), `sSbNow`, `sSbReal`; names go through `CloudedSaveGuardCore.File`, captured by `SbTarget` / `SbAsked`. `sSbOwedName`, `sSbLaterWant`, `sSbLaterAs`, `sSbLater`, `sSbLaterAgain`, `sSbLaterName`, `sSbOwed`, `sSbOweTask` are gone. `SbQueueSave` is merged into `SbQueue(kind, asked)`; null name = unknown, told, never written.
- `SeparateSaveHook` reads `old` after its wait: before it, SaveName could be the worker's temporary name.
- Every open entry is noted at a quit or world quit; an unnamed one is told as "a new game" also next to named ones.
- Compiles for 1.67 and EA 1.69 (TS3_BUILD_DIR in the temp dir). Not run in game.
- Open: `waitinglocals` not rerun after the compile fix (it runs build-fixes.ts into the worktree's `build/`).
- Open: a save asked inside a task between the worker's SaveName write and the gate still reads the temporary name in EA's own code (`SbLater` covers only saves asked outside a task).
- Open: an in-task save that waited behind a Save As still lets EA write the new SaveName; its record is used only when a trip stops it.
- Open: a waiter destroyed with no trip (quit, load) still returns silently (`SbDestroyed`), docs/1061 section 7 wants a note.

## Three save-name gaps (2026-12-28)
- Closed, each with a savebarrier row and mutants: waiter destroyed with no trip is noted in `save-lost.txt` and shown (not written first: the held quit/load path holds only for the list worker, and holding for an in-task waiter would be a new wait); a save waits while another task has SaveName lent (`SbLent`); an in-task save keeps the name it was asked for (`SbLend` / `SbGiveBack` in `DisposeSaveHook`, forces synchronous when it lends).
- Open: move and travel kinds (`CloudedSaveGuardCore.Ignored`) do not wait or lend. A direct `SaveGameSynchronous` call (not through `SaveGame`) waits but does not lend. Destroy order against `OnWorldQuit` not verified in game.
- `waitinglocals`: stale allow line for the removed `SbLater` lambda deleted.

## One SaveName owner (2026-12-28, seventh review)

- Built: docs/1061 section 7.1 (invariant, claim sites, limits). Product f93e945e5, rows red first in 0aac25b3e.
- After the last product edit, all exit 0: savebarrier (74/74 queued-save mutants, 8/8, 36/36), saveguard with sepsave
  (404 checks), saveaudit, compaction, travelhold, cloudedcarry, waitinglocals. 1.67 and EA 1.69 compiled into a temp dir.
- Behaviour changes: move and travel saves wait for the owner (ceiling as for a running save); a Save As owns `SaveName`
  while its name dialog is open, so other saves wait behind it; a direct `SaveGameSynchronous` that waited writes the file
  current when asked.
- Not covered by a behaviour row: the real `SeparateSaveHook` under another owner (claim sites are text checks in
  savebarrier; sepsave stubs `SbLend`/`SbGiveBack` and only counts that every exit releases).
- Open: not run in game, including what `Simulator.GetTask` returns for a destroyed task whose `finally` has not run; the
  two limits in 7.1; no push.

## Eighth review (2026-12-28)

- Fixed, one commit each: `SbLend` never writes `SaveName` under a live owner from a task, and a move or travel save
  waits while the owner lives (891af2f92); sepsave compiles the real claim region (c95ed6247); a kept name remembers
  the player's `SaveName` (4b20e64f5); 7.1 known limits (39aea2a1b); `GetTask` self-check at the first claim in a task,
  logged as `save-barrier: GetTask(current) ok=0|1` and required/forbidden in
  `tools/harness/queues/save-matrix-separate-save-1227-ea.json`.
- Not run in game. If `ok=0`, a destroyed owner holds `SaveName` until a world quit and waiting saves wait with it.
- 1.67 and EA 1.69 compiled into a temp dir.
- Ninth review passed. Then: a 10-minute ceiling on a move or travel save's wait for a live owner (`SbHung`, 6aa060e8e)
  and two 7.1 limits (20b304df7). After them: savebarrier (79/79 queued-save mutants), saveguard, saveaudit, compile
  1.67 and EA 1.69 all exit 0. No gate-check, selftest-all, package build or game run.
- "Passport rename": not in this handoff and no rename target found, so nothing done. 7.1 only says "A rename after a
  save was owed (Save As, Passport): the entry keeps the name it was asked for" and "A Passport upload that deletes the
  old name: not checked."

## FvcRoad stall fix brought in (2026-12-28)

- Cherry-picked 108165433, 1d6aa5b11, 98769d19f, c3c9e7fc5, 105106c1e, 318fbff58, f29f7f5d0; only docs conflicts.
  farview (after a stale save pin fix) and farwalk exit 0. No package build, gate-check or game run.
- householdexempt exited 1 here (unlisted scope site in CloudedSaveBarrier.cs); listed since, see the next section.

## Late owner after the ceiling (2026-12-28, not run in game)

- One rule, `SbLate()` (DisposeSpread.cs), replaces `SbMine()`: nested and outer owners, the write, the separate save.
- Awake-time cap in `SbWait`; householdexempt site listed; docs/1061 7.1 updated.
- A late task drops nobody (`SbHung`): else its nested call could drop the newer save's claim after 10 more minutes.
- Late options save: `FarSaveDone` now skipped (it keys by the loaded save, so it could mislabel the newer save's far block);
  `StoneSidecarSave` only logs a line, `PlayedSyncKey` only rereads the loaded save's key: both left.
- The write refusal (result 11) has a source-shape check only: the delegate is anonymous inside `SaveHook`, which the suite
  does not compile (it stubs `SaveHook`).
- Open: EA's dialog `set_SaveName` after a drop.
- 2026-12-28 on the final tree: compile 1.67 and EA 1.69, savebarrier, saveguard, savekept, saveaudit, householdexempt exit 0.
