# managed-born-review-1229 handoff

Base 8cb94ce3cb. Code reading only, no game run.

## Done
- Item 1 (CloudedBorn.cs forced replay): real by reading. Catch per lot in CbSaveFlush and CbRunChecks. Commit 7b8e7d8c5f.
- Item 6 (pre-start lots replayed by a forced save): real, same commit.
- Item 2 (second trip-home request): real, commit ae877790db. Automatic ends that can ask again while the hold runs
  [inferred]: Household.OneDayPassedVacationUpdates (GameStates.UpdateTelemetryAndTriggerTravelBackToHomeWorld),
  the last Sim's early departure, TimePortal. PlayerMadeTravelRequest is only set inside EA's ReturnFromVacationWorld,
  which our task has not reached yet during the hold.

## Left
- Item 3 (CloudedBornScript.cs:63 BsGroupLoaded): not decided. Hook is LoadSaveManager.ObjectGroupLoaded
  (CloudedBorn.cs:373); native calls ScriptCore BeginLoadObjects, which makes a new mObjectGroupReader per load.
  Whether that happens during play is native; see docs/370 near lines 261, 3480, 7134-7161 and docs/399 line 794.
  BsCapture resets all held state (BsReset), so if it does happen the finding is real. Proposed guard
  `if (sCbWorldStarted) return;` (false again at world quit/load: CloudedBorn.cs:490, :558; true at :3554).
- Item 4 (CloudedSaveBarrier.cs:431 / SaveRun.Cur; CloudedSaveGuardCore.cs:134 MoveReset). The save-review branch
  also edits CloudedSaveBarrier.cs (near :617): keep the edit small.
- Item 5 (CloudedBornScript.cs:181-197): index removed before the bind; keep it until success.
- Item 7 (CloudedBornUrn.cs:219-229, BuReset :49,60).
- Item 8 (CloudedBorn.cs:3224-3243).

## Tests run (all rc=0)
saveaudit, travelhold, pageincollections, cloudedworldtypes, cloudedidentity, cloudedcensus, bornensure (see report).
Not run: selftest-all, gate. Other tests that read CloudedBorn.cs were not run.

## Second agent (context cap)

Fixed by reading, commit "cloudedborn: second review findings" (no new behaviour test yet: add them, shown to fail without the fix).
The seven findings of agent a144cdba08db19456 (P1-P7):
- P1 CbDropKeepTwins records sCiTwinDropped, so holders keep the original.
- P2 a held or non-empty-inventory twin candidate is kept. Kept-spawn and mark ids are NOT excluded: the docs/370 219.9 twin may carry a world-file id.
- P3 sCbKeepLive cleared at world quit and before each page-in.
- P4 mark lists cleared when a world load has another game guid (sCbMarkGuid, refreshed at each save).
- P5 CbPageAll catches per lot, ResetException goes through.
- P6 both twin drops use CbDestroyGated.
- P7 CbMark records keep ids (Mark 6) and mark lists before the calls that can throw.
Not compiled against the EA DLLs: check tw.InInventory / tw.Inventory.IsEmpty with the managed build.

## Third agent
- 4 fixed (94a784bb0e): unnamed save asks `!CnThere(last)`; `SaveRun.Cur` reset in MoveReset. Cases in SaveOverlapTest.
- 5 fixed (2f895518e8), 7 fixed (9f3892c216), P1-P7 tests (c6c70e40e1): tools/selftest/bornreview.
- Mod compiles against the EA DLLs; `tw.InInventory` / `tw.Inventory.IsEmpty` compile.

## Still open
- 3, RE question (not solved): in TS3W.exe, does any caller of ScriptCore `LoadSaveManager.BeginLoadObjects` (new
  `mObjectGroupReader`, then `ObjectGroupLoaded`) run while a world is already playing (after `OnWorldLoadFinished`,
  e.g. lot import, household move-in, travel companion load), or only during a world load? Start: docs/370 near lines
  261, 3480, 7134-7161 and docs/399 line 794. If it runs in play: `BsGroupLoaded` (CloudedBornScript.cs) calls BsCapture,
  which resets all held state; guard `if (sCbWorldStarted) return;`.
- 8 and the rest of P4: traced, fixes NOT made yet, see "Fourth agent".

## Fourth agent (context cap: traced only, NO code changed since 39e93a9e8a)
All by reading [verified in source] unless marked. Line numbers are those of 39e93a9e8a.

### Finding 8: confirmed
- CbLoadSnapTake (CloudedBorn.cs:3270) compares only the game guid. Save As and every later save keep that guid; the native
  manifest uses guid + clock. So S2 saved, then S1 loaded: S1's lots are compared with S2's snapshot, and CbCarryLedger
  (:3239) gives S2's ledger to the page-in check (:2467) and to the save guard (CloudedSaveGuard.cs:1093).
  sCbReloaded also stays true from the last reload until world start, so checks before it read the stale ledger.
- Same fault, worse: sRcSaved (re-cloud census per lot) is kept on guid only (CloudedRecloud.cs:134). SgSource
  (CloudedSaveGuard.cs:1050) uses it as the lot's source, so an older save's lot is judged against the newer save's
  contents: a false "lost" (refused save) or a hidden loss.

Fix to make:
1. CloudedBorn.cs: `static long sCbSaveTicks;` beside sCbSaveGuid, set to SimClock.CurrentTicks in CbSaveSnapTake after the guid.
   New `CbSnapFor(ulong game, long ticks) { if (game == 0 || game != sCbSaveGuid || ticks != sCbSaveTicks) CbSnapClear(); }`,
   called as `CbSnapFor(g, t);` right after `CbMarkDataFor(g);` in CbWorldLoaded.
2. CloudedRecloud.cs: `static long sRcSavedTicks;` and
   `RcSavedFor(game, ticks, trip) { return game == sRcSavedGuid && (trip || ticks == sRcSavedTicks); }`; RcWorldLoaded clears the
   three lists when `!RcSavedFor(g, t, GameStates.IsTravelling)`. The trip exception is needed: a return trip loads the travel
   save on a later clock.
3. CloudedSaveBarrier.cs: set sRcSavedTicks in SbSnapshot, the line before its CbClock call (NOT in RcSaveBegin: the settle
   passes sleep between the two); the failed-write rollback (:629, :688) keeps and restores it like rcGuid.

### Rest of P4: the same-guid case is refuted, a guid 0 hole is confirmed
- The mark lists are written only by CbMark (:728) and its houseboat step (CloudedHouseboats.cs:368), once per .world load.
  They describe the world file, not a save, so an older save of the same game reads the same lists. After a trip they hold
  only the trip world's lots; the home lots then take the "not in this session" path, as after a restart. sCiRef
  (first page-in ids) only feeds the diagnostic equal/differs counts. No contents are lost or doubled by this.
- Hole: a never saved new game has guid 0 (native ClNoGameYet), and CbMarkDataFor (:589) returns when sCbMarkGuid is 0.
  New game B, not saved, then load save A: A is judged by B's lists (SgSource, BuWorldLoaded, twin rule).

Fix to make:
1. CbMarkDataFor: `if (game == 0 || game == sCbMarkGuid || (sCbMarkGuid == 0 && sCbMarkClasses.Count == 0)) return;`
   Keep the empty-list case: clearing also runs CiEpReset and FpClear, which must not happen on a session's first load.
2. CbClock: `if (g != 0) sCbMarkGuid = g;` so the first save's guid names the lists. CbClock runs only for the playing world
   and right before the snapshot; the assignment at :3255 is then not needed.
Do not clear the lists on a clock mismatch: a second new game pages in with the first game's lists by design.

### Minors from the review of 39e93a9e8a
1. BsBind (CloudedBornScript.cs:186): real if AddObjectPostLoad can give another nonzero id (not checked in EA's code). Fix: log,
   then `if (got.Value == 0) continue;` and go on otherwise (hold removed, alarms and the served Sim handled), with
   `sBsBound.Add(got.Value)`.
2. BuParkOne (CloudedBornUrn.cs): real. Fix without a restore: move the RemoveAlarm line to after `sBuPark++`, before
   DestroyObject. Do not rethrow the ResetException: CbWorldLoaded's own catch would swallow it and the other stranded urns
   would stay unparked.
3. Travel save with sCnName null: DsRefuse(travel) never refuses, the save is written with a notice, but without a safety copy.
   Not refused, so no fix made. A town move goes through SbMoveLost; not traced.
4. CbPageAll catch: CbPageIn sets `judged` only after SgLoaded, and its comment says a throw before that never leaves the lot
   as loaded; the save guard asks again (SgOut). The code after :1779 was NOT read: finish this check.
5. docs/index.md line for this handoff: not added yet.

### Tests to add (tools/selftest/bornreview)
Cut CbClock, sCbSaveGuid..sCbReloaded and the sRcSavedGuid block into the model world (needs SimClock, CloudedIc.Clock, a CbSnapClear
counter; the add result and a throwing DetachObject as knobs). Cases: older save of the same game drops the snapshot, its own save
keeps it; re-cloud rows the same plus the trip case; guid 0 lists dropped; lists kept after the first save; refused add stays
held, another id does not; failed detach leaves urn and alarm. One mutant per fix, plus wiring checks for the call in
CbWorldLoaded, the SbSnapshot stamp and the rollback.
Then: bornreview, savebarrier, saveaudit, cloudedcensusflags, every other self-check that reads the edited files, the mod build.

## Needs a game run
Save As then plain Save (safety copy taken again); travel / town switch then save; born new game urns and script-state
binds after page-in; keep-twin drop.

## Fifth agent (the traced fixes, made)
- Done, each with a case and a mutant in `tools/selftest/bornreview`: finding 8 (snapshot), re-cloud census by save clock, guid 0 mark
  lists, born urn alarm after the detach, script bind under another id.
- CbPageAll's per-lot catch: checked by reading, no fix. CbPageIn catches its own load errors (`Thrown`: an unjudged page-in is
  -99 and the row stays). What can reach the CbPageAll catch is thrown before the load (lot untouched) or after `CloudedIc.Done`
  (verdict already given), so the catch adds no half-paged lot to a save.

## Open
- A travel save with no name (`sCnName` null) is written with a notice but gets no safety copy. Not refused, not fixed.
- The town move path (`SbMoveLost`) for the same case is not traced.
- The BeginLoadObjects question above (item 3 of the third agent).

## Self-checks that were red on this branch (settled 2026-12-29)
All four were shape checks pinning old source text; the new behaviour is right, no shipped line changed.
- `saveguard`, `cloudedtwinslot`: `sCbKeepLive.Remove(id)` now stands before the native page-in (finding P3). saveguard
  requires the line, twinslot allows it (its subject is the baseline).
- `cloudeds2`: the unbound replay is a multi-line block with a catch; the data-object note still comes before it.
- `identitykeep`: the twin goes through `CbDestroyGated` (which calls `Destroy`); the check pins both.
- `savecomplete`: red at 8cb94ce3cb too, same text ("mutant survived: no-empty-lot switch ignored"), not ours.
