# trip-hold-port-1228: move-cancel cases (2026-12-28, analysed, NOT implemented)

Companion to trip-hold-port-1228.md (read this one first for the open work). State: head 196d27ec0 plus this note. No code,
test, build, builds.json, queue, PLAN.md or docs/1001 change. Nothing run, pushed or merged. Registered builds (51ff79f05)
still lack the review fixes. Paths: mods/ts3fixes/src. Verified = read in source or game-copy/il-ea169 (static only).
One commit per case, each with a check that fails without it.

## Facts [verified]
- EA move save: MovingWorldUtil.SaveGameForWorldMove calls OptionsModel.SaveGame (synchronous) BEFORE
  WorldMoveRequested = true and before MovingWorldName is set (GameStates.MoveToWorld sets MovingWorldData later),
  so the SeparateSave redo (CloudedSeparateSave.cs:322) is not blocked by WorldChange for a move.
- TriggerTravelToOtherWorld passes `saved` on to the car interaction: saved=false with no refusal = move goes on unsaved.

## Cases, all confirmed by reading; planned change
1. CloudedSaveBarrier.cs:467: after SbRunRedo,
   `if (kind == CloudedSaveGuardCore.kMove && r != 0 && !run.sSgKeepOld && !sSgMoveRedo) run.sSgKeepOld = run.sSgMoveFailed = true;`
   The redo's own run joins sSgKeepOld=false and SeparateSave takes its SaveRun once, so never a second redo.
2. CloudedSaveBarrier.cs:589 (kind == kMove, noSim != null) and DirectSave.cs:122-133 (DvRecheck, caller CloudedSaveBarrier.cs:633).
   Plain "ignored" would overwrite the old save, so:
   `bool SbMoveLost(string names, bool there) { SaveRun.Cur.sSgMoveFailed = true; SgSay(MoveSimNotice(names)); if (!there || SaveRun.Cur.sSgNewName || sSgMoveRedo) return false; SaveRun.Cur.sSgKeepOld = true; return true; }`
   - line 589: `copy = kind != kMove && ...` (never copy-only for a move). Add BEFORE the existing if:
     `if (kind == kMove && noSim != null && SbMoveLost(noSim, there && !go))` with the same rollback return.
     Keep the text `if (noSim != null && !copy && !go && DsRefuse(` (clearnpc selftest asserts it) and add `|| kind == kMove` to its argument.
   - DvRecheck(ignored, move, there): `names.Length == 0 || !(move ? SbMoveLost(names, there && !go) : DsRefuse(ignored, names))`.
   - line ~673 (go copy failed): `DsRefuse(kind == kMove, noSim)`; r != 0 then takes case 1's redo. Update clearnpc/run.ts:28.
   - Without the SeparateSave hook the move is cancelled (no dialog, nothing overwritten).
3. CloudedTravelHold.cs:489 MoveHook: `cancel` false and `saved` false = SbRun never ran (EA refused, SbLate before it, name
   dialog cancelled). If !SbBusy() && !SbLent(): one redo: m = Responder OptionsModel;
   name = SepName(LoadFileName or SaveName or "Move", CnThere); set sSgMoveRedo (SgSaveKind, CloudedSaveGuard.cs:466,
   returns kMove while set), WorldMoveRequested=false, SaveName = name + ".sims3", saved = m.SaveGame(true, true, false);
   cancel = SaveRun.MoveTake(task) || !saved; restore flag and WorldMoveRequested (true when saved); on failure restore
   SaveName. No free slot: cancel. SbLate inside the write: unchanged (cancels).
4. Redo fails: MoveHook cancel branch adds SgNotice(kMoveNotSaved).
5. CloudedSeparateSave.cs:344: `run.sSgMoveFailed ? MoveNewNameNotice(lots, name) : CopyNewNameNotice(...)`.
   New field next to sSgKeepOld (CloudedSaveGuardCore.cs:119), texts next to CopyNewNameNotice (:296).
6. CloudedTravelHold.cs ~514 ThHomeAsk:
   `{ sThDays.Clear(); bool ok = false; try { ThHomeGo(traveler); ok = true; } finally { if (!ok) { ThHomeOff(); if (!SbBusy()) SaveThaw(); } } return; }`
   travelhold/run.ts cuts this method against model types: check the stubs.

## Proposed notice texts
- MoveNewNameNotice: "Your earlier save was not changed, because the first try to save for the move did not work. The game was saved as \"NAME\" and you are now playing that save."
- MoveSimNotice: "These Sims could not be saved completely: NAMES. Your earlier save was not replaced."
- kMoveNotSaved: "Your move did not start because the game could not be saved. Free some disk space or try again."

## Tests
Regex/mutant rows: travelhold/run.ts:72-73 (`if (move) run.MoveCancel = r != 0;` stays), savebarrier/run.ts:79,148,
clearnpc/run.ts:27-28,154, directsave/run.ts:27,61. Run singly: travelhold, savebarrier, saveguard (incl. sepsave),
saveaudit, householdexempt, clearnpc, directsave.

## Then
Build 1.67 and EA 1.69 (absolute refs), refs-resolve-check both, register in builds.json (replace 51ff79f05 rows),
pin queue trip-hold-port-1228, PLAN.md and docs/1001 section 11.

## Progress (2026-12-28, second agent, stopped at the context cap)
Done: case 3 (136fd2723, includes the kMoveNotSaved cancel notice of case 4 and MoveNewNameNotice) and case 1 (next commit).
- Case 3 redo is SaveGame(true, true, false): synchronous, forceUseSaveName. sSgMoveRedo is the redo's task id, not a bool.
- Case 1 sets run.sSgMoveFailed (field added). Case 5 only needs the notice choice at CloudedSeparateSave.cs:344 (still says
  CopyNewNameNotice there: misleading for a move until then).
- With the travel hold switch off (ThOn false) case 1 does not run; a SeparateSave redo from another cause could then be followed
  by MoveRedo (two redos). Not handled.
- The saveguard test model got Simulator.CurrentTask (case 3 broke its compile until the case 1 commit).
Passing singly: travelhold, savebarrier (mutations 84/84), saveguard with sepsave.
Open: case 2, then 4 (check only), 5, 6. Not run: saveaudit, householdexempt, clearnpc, directsave; the new `// mutant:` lines
(two in CloudedTravelHold.cs, two in CloudedSaveBarrier.cs) alone.

## Progress (2026-12-28, third agent)
Coded: cases 2, 5, 6, one redo per save (sSgRedone, also with the travel hold off) and the test op `saveguard-throw`
(log line `save-guard: TEST MODE throw armed`). Case 2 differs from the plan: a go-on save (old save copied first) does not
call SbMoveLost, its "not replaced" text would be false. MoveSimNotice says "Some Sims may not be saved completely." when the
check itself threw (names "?"). Case 4: the cancel notice came with case 3.
Left: see the next commit note for the selftest rerun; then the plan's "Then" section (builds, builds.json, queue pin, PLAN.md, docs/1001).
householdexempt FAILs on CloudedTravelHold*.cs scope lines this step did not touch (sites.json not updated by the port).
Not run: the new `// mutant:` lines alone.

## Progress (2026-12-28, fourth agent, stopped at the context cap)
Done: (1) sites.json: four ThReselect lines listed, the stale warn line removed (the failure is older: 30e259d09 has the same code).
No code change: the trip is the player's own and ThReselect only selects its household again. (2) a move not saved gets the
new-name try also after our own refusal (no separate-save hook); kMoveBusy / kMoveNoName / new kMoveNotSaved give the reason.
(3) a move whose old-save copy failed no longer calls DsRefuse (its move texts claim "written anyway").
(4) "travel-hold: go travel tries=" is logged by ThHold; "travel home given up" is gone from the code; saveguard-off raises no
notice itself. "board refused by the hold" needs ThReset (world teardown) under a sleeping waiter; kept.
All five selftests pass singly (logs in build/). Left: (5), the `// mutant:` lines added in 27fd7cc8f and in this step, not run.

## Progress (2026-12-28, fifth agent, stopped at the context cap)
`// mutant:` lines added since 27fd7cc8f run (9): 5 killed at first, 4 survived; checks added for the 4 (travelhold, saveguard,
savebarrier run.ts). clearnpc's go-on copy assert updated to 2a789e24d (70/70). directsave, householdexempt, saveaudit,
travelhold, savebarrier pass singly. CloudedTravelHold.cs was committed with CRLF, which made the whole file conflict: now LF.
Left: saveguard rerun after this commit if not seen green; builds (ts3fixes 1.67 and EA 1.69), builds.json, PLAN.md, fix ledger,
docs/1001, docs/index.md. ts3agent: not checked for changes.
Merge into merge/clouding-release-1228: target changed SaveRun.Hold()/Yield() (932a38b54) to int + SaveRun.Back / SaveSleep;
auto-merge takes it in CloudedTravelHold.cs, but test stubs conflict (saveaudit, savebarrier, travelhold run.ts): keep both
sides' members, use the target's Hold/Yield form. Compile the merged tree before calling it done.
CloudedTravelHold.cs, two hunks: (1) ThOnce: keep `finally { SaveRun.Back(held); }` closing the try, then `SgTripLoss();`;
(2) ThWait loop: keep our `sThAsked = true` line, then the target's `SaveSleep(0);`. All other product files auto-merge.

## Progress (2026-12-28, sixth agent, stopped at the context cap)
The three "did not start" notices are gone: a town move is never cancelled (docs/1001 11.1). Trip with a failed safety copy: already
right. travelhold, savebarrier (8/8, 36/36, 84/84), saveguard, saveaudit, householdexempt (136/136) pass singly. ts3fixes builds
for 1.67 and EA 1.69 (not registered). Left, hand mutants only: the hold-off trip home one (CloudedTravelHold.cs ThHomeAsk), the
separate save "move's second try claims a failed copy" one, and the three new ones in MoveHook / MoveRedo.
Not looked at: ThSay "The trip home did not start ..." (CloudedTravelHold.cs ~235, ~242), judge against warn-don't-interrupt.

## Progress (2026-12-28, sixth agent, stopped at the context cap)
Done (2d773f340): both "The trip home did not start" paths get one second try (ThReselectTwice; ThHomeGo retries once, never
when the world is already changing, ResetException rethrown). travelhold passes; the other selftests and builds were NOT rerun.
Verdicts: both messages can still show after the second try. Unselectable: Traveler does nothing without its travelling
household, so going on is a no-op. Throw twice: the game's own failure. No save is written by us on either path [inferred];
the Sims stay in the vacation world and the trip home can be asked for again.
Search for other stops (read, not changed): "board refused by the hold" and ThEditStays are reached only at world teardown
(every ThHold / ThOnce path returns true) [verified by reading]. BoardOrig refusals are EA's. Traveler holds never refuse.
The town move always goes (cf7c86fd7). TravelFix1214 `portalboarding` DOES refuse a time portal trip, by EA's own final
boarding check that EA skips for a solo traveller (docs/2052 §8): an EA bug fix, but a refusal we add; ask Rodney if unsure.

Left, in this order (rule review of cf7c86fd7: FIX FIRST; paths under mods/ts3fixes/src; failing case first for 1-3, one mutant each):
1. MAJOR CloudedTravelHold.cs, MoveRedo `while (SbBusy() || SbLent())`: no ceiling (skips the 10 min SbHung drop) and a
   throw is outside the try. Replace with `SbWait(CloudedSaveGuardCore.kMove, System.Environment.TickCount, false, null);`
   (CloudedSaveBarrier.cs SbWait; it rethrows ResetException). Update the mutant line above MoveRedo and MoveStubs.cs.
2. MAJOR CloudedTravelHold.cs, MoveRedo `catch (Exception x)`: swallows ResetException, a quit or load then goes on into
   MoveOrig. Add `catch (Sims3.SimIFace.ResetException) { throw; }` before it. (The trip home retry already does this.)
3. MAJOR ClearNpc.cs CnThere / CloudedSaveGuardCore.cs SepName: every name test lists all saves again, an unreadable list
   counts as taken, up to 9999 listings in one frame. List once into a set (CnAny, ClearNpc.cs:74), SepName returns null if
   the listing throws. Callers: CloudedSeparateSave.cs:274,330, CloudedTravelHold.cs MoveRedo, DisposeSpread.cs:374.
4. MINOR CloudedSaveGuardCore.cs kMoveUnsaved / MoveNewNameNotice "Your earlier save was not changed": not certain when
   EA's write failed after its backup step (CloudedSaveBarrier.cs SbRunTwice): then point to the game's .backup.
5. MINOR CloudedSaveBarrier.cs:431 comment "MoveHook stops the move" is false.
Then: the mutants (two older text asserts, three in MoveHook/MoveRedo, three new trip-home ones in CloudedTravelHold.cs, one
per item above), savebarrier / saveguard / saveaudit / householdexempt singly, builds 1.67 and EA 1.69, ledger, PLAN.md
line, docs/1001, and `git merge-tree` against the head of C:\ts3wt\clouding-merge-1228 (not run by this agent).

## Progress (2026-12-28, seventh agent, stopped by the context hook)
Done: review items 1-5 (07f6af2ca, 6c78c7564, a7e9b1b3f, 05c624b49, 11f5d29f2). ThTry/ThWaitTry rethrow ResetException too.
travelhold, savebarrier (84/84), saveguard, clearnpc, saveaudit, householdexempt pass singly (saveguard and clearnpc before
the comment and notice text commits, not rerun). Hand mutants: 11 KILLED (second move save, one-listing names, trip home second
try, hold-off trip home, separate save "failed copy" claim). The "second redo" mutant line was stale (NOMATCH); rewritten, NOT run.
Left: builds 1.67 and EA 1.69 (product changed, only harness cuts compiled), fix ledger, PLAN.md line, docs/1001,
`git merge-tree` against C:\ts3wt\clouding-merge-1228, item 7 (portalboarding: not read). kSepFailed still says
"Your earlier save was not changed" (not in scope of item 4; judge it).

### Trip with a failed safety copy (read only, CloudedSaveGuard.cs SgKeepWrite, CloudedSeparateSave.cs SgCopyFirst)
- Hold: makes no copy, only warns; ThHold returns true, the trip goes [verified].
- Copy-first fails or throws: copy=-1; the separate save writes under a new name, old file untouched; with no free name the
  copy is left to SgKeepWrite [verified].
- SgKeepWrite, copy fails: written with kKeepFailed / kKeepFailedTrip, or refused (11, sSgKeepOld, new name instead). EA ignores
  the result of a travel save, so the trip goes; a town move tries once more, then goes unsaved with kMoveUnsaved
  [inferred: the definition of `damaged` for travel saves was not read].
- Last good data: the copy only reads; a trip writes the working copy, the save file changes at the next save. Retried: the next
  save judges the lots again and tries the copy again [inferred]. No rule break seen.

## Progress (2026-12-28, eighth agent): verify and records done
Head selftests pass singly: travelhold, savebarrier 84/84, saveguard, clearnpc 70/70, saveaudit, householdexempt 136/136,
hookbodies, travelfix1214 36/36 (holds `portalboarding`; switch OFF, branch does not touch it), waitinglocals (needs TS3_REF_DIR).
"Second redo" mutant KILLED. ts3fixes builds 1.67 and EA 1.69; refs-resolve: only the known ForceWitchWandsHandlers.cs:151 on both.
Registered `ts3fixes.package.trip-hold-port-1228b[-ea169]`; queue `trip-hold-port-1228` still pins the old EA build (51ff79f05):
repin before a game run. No selftest-all, gate, run or push.
Merge (not done): 6e39f051e conflicts in CloudedSaveBarrier / DirectSave / CloudedSaveGuard / CloudedSaveGuardCore. Keep its
no-refusal structure (SbNewName, warn) plus our move carve-out (SbMoveLost; no SbNewName for kMove at the failed-copy line);
SgShortReset and SepIn/SepHas: keep both. merge/clouding-release-1228 (c8da9938b): as the fifth agent wrote. Neither compiled.
