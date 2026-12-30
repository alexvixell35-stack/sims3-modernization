# bodiless-sim-keep-1224: a Sim without a body across save and travel; far school bus riders

Status 2026-12-24: **investigation only. No code changed, nothing compiled, no selftest, no queue.** Stopped at the context limit.
Branch `bugfix/bodiless-sim-keep-1224` from `merge/follow-up-fold-1224` @4213112333. Not pushed.

## Task decisions (Rodney)
1. Refusals for an NPC without a Sim stay separate from the safety copy's "refuse once, then warn": never save when that loses a Sim.
2. FsbEmpty may take a household Sim off the bus (the bus is being removed). Document at the code and in docs/1024.
3. 12-22 rule still stands. Order: rebuild (EA or sidecar) first. If that fails:
   - non-household Sim that is a removed, unreadable one: clear it from the save with the existing `clearnpc` code
     (`ClearNpc.cs`, `ClearNpcCore.cs`), with a log line naming the Sim. No second clearing path.
   - a Sim that is only paged out or not loaded yet is not unreadable: never clear it; recover or refuse.
   - household or unknown scope: repair, reset, then refuse.
   - Test both sides: unreadable NPC cleared, paged-out NPC kept.
4. New behaviour behind switches, ON by default.

## Does EA rebuild a bodiless resident in a vacation, university or future world?
Answer so far: **unclear, no generic rebuild found**, so build the sidecar. Same answer for all three world types; no
world-type branch was found that would differ. Static, EA script DLLs, not run.
- [verified, read] `GameStates.PostTravelingFixUp` (Sims3GameplaySystems): instantiates only new children of travelling mothers
  and aged-up active-household Sims.
- [verified, read] `SimDescription.PostLoadFixUp`: the only `Instantiate` seen in the part read is for boarding-school pupils
  when EP4 is not installed.
- [inferred] `RoleManagerTask.FillInWorldRole` (has a world-type test) fills role Sims only; not a resident rebuild. Not read.
- Not read: `Household.PostSimDescriptionLoadFixup`, the rest of `PostLoadFixUp`, `LotManager` load, `ImportTravellingHousehold`
  (`GameStates.cs` ~2059-2350), service and ambient creation in away worlds. The scan only matched methods whose name contains
  Load, Fix, Startup, Start, Arriv, Travel, World or Init and that test `CreatedSim == null`.

## What exists (read in our code)
- Home world load: `UdReinstate` (UnloadDesim.cs ~502) makes every resident with a home lot and no Sim, outside household,
  away, dead and role scope. `UdReinstateArm` (~468) never arms it in vacation, university or future worlds (`ArmOn`).
- Travel, move and hold saves: three more build rounds (`UD.SaveRounds`, DesimSave.cs ~598-618), then written with the Sim lost
  because EA ignores a refusal there. That is the open loss.
- `FarSidecar.cs` / `FarSidecarCore.cs`: per-save sidecar through ts3native (`far: open/put/commit`, `[Far] Sidecar` default 0).
  It is tied to the far-object switches; a lost-Sim list must not depend on them.
- FarSchoolBus.cs `FsbEmpty` already takes every passenger (household included) off with EA's `Car.GetOut`, and `FsbDropObjects`
  destroys nothing while a rider is left or unreadable; `FsbSaveFlush` keeps such a bus in the save. No ride carries children.

## To build
1. Lost-Sim sidecar list: ids (with name and home lot) still lost after the save rounds; one file per save key, written after a
   save that returned true, CRC like the far sidecar. On every world load (all world types) rebuild exactly those ids with
   `UdRsInstantiate`, keep the entry until the Sim has a body. Do not rebuild other bodiless Sims in away worlds (EA may have
   left them so). Missing or damaged list at a point that needs it: refuse, with the Sim's name (a travel save cannot be refused
   by EA: find where to stop the trip, `CloudedTravelHold.cs` gates). Check: report a listed Sim still missing after arrival and
   return.
2. FsbEmpty: fallback when `GetOut` leaves the rider aboard: routable spot (`World.FindGoodLocation` or `FrbAt`), cancel the
   ride interaction, pop the posture, check school state. Bound the retry (today once a second for ever): after N tries stop
   asking, keep the bus, log once. Household comment at the code, row in docs/1024.
3. Selftests: rebuild fails, list missing or damaged, no routable place, household aboard, two passengers, save during emptying.
4. Queues, not armed: Sim count before and after for save/reload, travel out and back, bus case.
5. Reserve counters and switch slots first (`tools/registry.ts`, `ts3-agent-merge`).
6. PLAN.md, docs/index.md, ledger.

## Session 2: design settled, no code yet (stopped at the context limit)

Nothing compiled, no selftest, no queue. Scope is the lost-Sim list only (FsbEmpty, paged-out refusals, RecordSkip belong to others).
Paths are under `mods/ts3fixes/src` unless said.

### Design (read in code, not run)
- **The list lives in native memory** (new section or file beside `native/ts3native/played.cpp`), so it survives travel and town
  move with no disk write. A travel save writes no save file (`savewrite.cpp` `SwMarkFile` gives no mark), so it needs none.
- **Identity = slot key + save mark** (`clouded.cpp` `ClSavedMark` / `ClLoadedMark`, hash of the written world file). One file per
  `<PlayedSaveKey>-<mark>`, temp file + `MoveFileExW`, keep the newest 8 per key. An older or other save has another mark.
- **Channel:** reuse the `played: ` text channel and op 6 (no new UserDiag op, no counter slot). Lines: `lostload <keep> <key>`,
  `lostadd <id>`, `lostdel <id>`, `lostis <id>`, `lostprobe <key>` (can write?), `lostsave <key>`. `PlAnswer()` today returns 0 while
  no played file is open: let lost lines answer without it.
- **Mark consumers:** `PlLoadedMark` needs a third slot (`kPlForLost`). `played: open` with another key zeroes the cache, so
  `lostload` must run after it (run it from the live-state tick, not the load hook).
- **lostload:** keep=1 (travel load `GameStates.IsTravelling`, or move `MovingWorldName != null` [inferred, check]) keeps memory;
  else replace memory with the file of the loaded mark; new game clears.
- **Record:** in `DsBeforeSave` (`DesimSave.cs` ~599-660), after the rounds: every id in `hhLost` and `n.Lost` that is still in the
  final lost set (after clearnpc; a cleared NPC is not added), for every save kind that gets written. Paged-out refusals stay as is.
- **Write:** beside `PlayedSeal()` in `CloudedBorn.cs` `SaveGameHook` (~1931, `r == 0 && !travel`, before `HmSave` consumes the mark).
  Also check the `copy`/`go` paths in `CloudedSaveBarrier.cs` pass through it.
- **Cannot be written:** probe before the save; household lost + probe fails = refuse where `UD.SaveRefuses` allows, else
  `SgNotice` with names. Failed write after a good save = `SgNotice` with names (mark 0 counts as failed).
- **Rebuild:** on every world load, all world types, walk `Household.EverySimDescription()`, ask `lostis`. `CreatedSim != null`,
  dead, not valid, or no household = `lostdel`. Away (`UdAway`: boarding school, vacation, passport, placeholder), household not in
  this world or no home lot = keep. Else `UdRsInstantiate(d, home)` (`UnloadDesim.cs` ~489), verify `CreatedSim`, `lostdel`; on
  failure keep and log. Not found by id = keep (other world). Do not rebuild anything unlisted.
- **No duplicates:** by SimDescription id only, `CreatedSim` check right before each make, one pass per load, run after
  `UdReinstate` in the same tick so its makes are seen. A removed Sim has no SimDescription; travelling-group members at the home
  world must be skipped (check `GameStates` travel data [not read]).
- **Switch:** `lostsimkeep`, `[Tunable] kLostSimKeep = true` in `Instantiator.cs` (~1073), case in `Fixes.cs` `SwDefault` (~2596),
  name list in `FarTake.cs` `sUhSw`, and wherever `repairlostsim` is listed (`PatchHandlers.cs`, `tools/setup/build-fixes.ts`).
- **Arm/tick:** `UdTick` (`UnloadDesim.cs` ~600) runs from `CbStep`; `UdReinstateArm` from `CloudedBorn.cs` ~3489
  (`WbCompleteHook`). Check both still run with clouding off; if not, use a `LoopTask` started from the world-load delegate in
  `Instantiator.cs` ~1857.
- **Then:** selftests (list damaged, truncated, other save, rebuild fails, Sim present, Sim died, save twice), queue not armed
  (count before/after travel out and back, save and reload), `docs/index.md`, `PLAN.md`, `docs/registry.md` note on op 6 lines.

### Known gaps of this design
- Game quit between a travel save and the next game save: memory is gone, but that travel is not a save either [inferred].
- Saves copied or renamed to another slot do not find their list.

## Session 3: native half built and committed (faa7c8ad13); managed half not written

Built: `native/ts3native/lostsim.cpp` (+ `played.cpp`, `played-test.h`). `build.cmd out-lost` built the asi, its selftest passed
(cut at every length, changed id, other mark, save twice, prune, cap). Not registered in builds.json; `selftest-all` not run; not pushed.

Channel (send `DiagLine("played: ...")` then `DiagSend(6, 0)` for the answer; no open played file needed):
`lostload <keep 0|1> <key>` (0 = file damaged: tell the player with SgNotice), `lostadd|lostdel|lostis <id>`, `lostany`,
`lostprobe <key>`, `lostsave <key>` (0 = list not on disk).

### Answers to the three open points (decompiled code, read, not run)
1. Town move: `GameStates.MovingWorldName != null` holds from `MoveToNewWorld` through the arrival load, but `LiveModeState`
   (~line 177-178) runs `SetupPostMoveData` + `ClearMovingData` when live mode starts. So **capture keep before live state**
   (where `UdReinstateArm` runs, or the world-load delegate): `keep = GameStates.IsTravelling || GameStates.MovingWorldName != null`.
   A tick that waits for `IsLiveState` and reads it then sees null: that would wrongly load the file (or clear the list).
2. Travelling group: travel data (`sTravelData.mTravelerIds`, private; `IsIdTravelling` answers only while `IsTravelling`) lives
   while the trip runs; the home world is loaded again only by the return (`EndVacation`, `IsTravelling` true until
   `ImportTravellingHousehold` finishes, then `sTravelData = null`). So a rebuild that waits `!IsTravelling` needs no traveller
   test. [inferred: no path read that loads the home world mid-trip]. A vacation save loaded from the menu is a normal load.
3. Clouding off: **not checked**. `UdTick` runs from `CbStep`, `UdReinstateArm` from `CloudedBorn.cs` ~3489. Check before using
   them, else `LoopTask` from `Instantiator.cs` ~1857.

### Left
- `LostSimCore.cs` (pure): per listed id: not found = keep; has Sim = drop + log; dead / invalid / no household = drop + log;
  away (`UdAway`, no home lot here, unreadable) = keep; else make (`UdRsInstantiate`, verify `CreatedSim`, drop; failed = keep + log).
  `LostSim.cs`: that pass once per load (after `UdReinstate`, `IsLiveState`, `!IsTravelling`, active household known).
- Record at the end of `DsBeforeSave` (`DesimSave.cs` just before `return names.Length == 0`): `lostadd` for ids in `hhLost` and
  `n.Lost` when the save gets written; `lostprobe` first. Write: `lostsave` in `SaveGameHook` (`CloudedBorn.cs` ~1931,
  `r == 0 && !travel`, key = `PlayedSaveKey()`, before `HmSave`). `PlayedSeal` only peeks the mark, so order with it is free.
  Failed probe / write with a lost Sim: refuse where `UD.SaveRefuses` allows, else `SgNotice` with names.
- Switch `lostsimkeep` ON (`Instantiator.cs` ~1073, `Fixes.cs` ~2596, `FarTake.cs` `sUhSw`, `tools/setup/build-fixes.ts` ~400,
  `PatchHandlers.cs` list). Managed selftests, queue (not armed), builds.json, registry note, docs/index.md, PLAN.md, ledger.

## Session 4: managed half written, compiles; gate not run
Done: `LostSimCore.cs`, `LostSim.cs`, record at end of `DsBeforeSave`, `lostsave` in `SaveGameHook`, load task from `CbWorldLoaded`
(runs with clouding off; `UdTick` and `UdReinstateArm` do not, both need `cloudedborn`), switch `lostsimkeep` ON,
`tools/selftest/lostsim/run.ts` (18 + 4 checks, 0 FAIL). `build-fixes.ts --tag lost-1224` built (refs check clean). Nothing run in game.

To check first (seen red after the change, not compared with 3d7240c79a):
- `tools/selftest/clearnpc/run.ts`: "cleared before the names are joined", "the repair only after the normal tries", "no sleep where it aborts".
- `tools/selftest/unloaddesim/run.ts`: csc fails.
- `tools/selftest/householdexempt/run.ts`: `CloudedIdentityUrn.cs` scope site (file not touched here).

Cases where a Sim can still be lost:
- Clouding native off or retail 1.67: there is no load mark, so the file is never read on a later load (the player is told). Travel within one session still works.
- `DsBeforeSave` throws, or stops early on a half-done clear: nothing is noted.
- Game quits after a travel save and before a game save.
- Save copied or renamed to another slot; more than 8 newer saves of the same key.
- A traveller lost on the way out is rebuilt only back home (no home lot in the vacation world).

Left: `selftest-all`, native build and lostsim.dll registration in builds.json, queue (not armed) and dry-run, docs/index.md, PLAN.md,
registry note (op 6 `lost*` lines), ledger. Worktree has a `game-copy` junction: remove the worktree only with `tools/worktree-clean.ts`.
Likely merge conflicts: `DesimSave.cs`, `CloudedBorn.cs`, `Fixes.cs`, `Instantiator.cs`, `FarTake.cs`, `build-fixes.ts`, `PatchHandlers.cs`.

## Session 5: red selftests cleared, half-done save noted; build and queue NOT done (context limit)

- Red selftests were already red at 4213112333: clearnpc (3 shape checks) and unloaddesim (csc) since 6b4057311c,
  householdexempt since 71301c3568. save-pagein-first does not fix them (it lacks 6b4057311c). Fixed here in their own commit.
- `DsBeforeSave` throws: the barrier's catch now calls `LsRecordThrown` (claims with no body). Early stop on a half-done clear:
  no change needed, it returns only for saves EA can refuse, so nothing is written. Not covered on a throw: household members
  bodiless without our claim.
- `LsRecord` logs `lostsim: noted N written=B`.
- Green after the edits: lostsim (mutants 15/15), clearnpc 38/38, householdexempt 141/141, savebarrier 7/7, saveguard.
  Not run: `unloaddesim/run.ts --mutate`, `selftest-all` (another one was running, pid 5876).

### Left
1. Native build (`native/ts3native/build.cmd <out>`; native sources unchanged since faa7c8ad13),
   `node tools/setup/build-fixes.ts --tag lost-1224` again (managed sources changed), ts3agent build (PatchHandlers.cs changed), ini;
   register all as `<kind>.lost-1224-steam167` in docs/data/builds.json with one lineage.
2. Queue, not armed. Model: `tools/harness/queues/repairlostsim-once-smoke-1223.json`, repros in `tools/harness/repros.json`
   (`repairlostsim-once-bp`, `travel-roundtrip-bp`, `desimsave-travel-bp`).
   - Force a lost body: `reflect_call Ts3Fixes.Fixes.RepairLostSimTest ["arm-norepair"]` (one never-played NPC; skips EA's make in
     the save). It needs that NPC to be taken Sim-less first, as in the model queue.
   - Require `^ts3fixes: lostsim: noted [1-9]` and `lostsim: (rebuilt|no longer needed) ` so an empty list cannot pass.
   - At the home world UdReinstate may rebuild before the lost-Sim pass: then the line is "no longer needed".
3. Missing test hook: nothing seen that reports Sim count and ids, or a Sim present twice. Small op needed, e.g.
   `Fixes.LostSimTest("census")`: descriptions count, hash of sorted ids, `lostany`, and the number of SimDescription ids found
   on more than one instantiated Sim.
4. docs/index.md, PLAN.md, registry note (op 6 `lost*` lines), ledger, gate-check.
- Scratch extracts of older commits are left in `probe-out/base-*` (ignored; plain files, no junction).

## Session 6: built, registered, queue written and dry-run (not run)
- `unloaddesim/run.ts --mutate` exit 0. Builds `ts3native.asi|ini`, `ts3fixes.package`, `ts3agent.package` `.lost-1224-steam167`, lineage `lost-1224`.
- New test op `sim_census` (ContentHandlers.cs); repro `lostsim-census-bp`; queue `tools/harness/queues/lostsim-census-smoke-1224.json` (dry run ok).
- LostSim.cs logs with its own `LsLog` (UdLog stops at 200 lines).
- Left: run the queue; a travel-out-and-back job; static review and pre-mortem sections; selftest-all and gate-check if the report lists them as not run.
- Not checked: the rebuild in `LsPass` has no clouded-lot test (UdReinstate holds such a lot far); the queue covers one never-played NPC only.

### Gate-check at c90dd5519c (2026-12-24, base merge/follow-up-fold-1224): not passed
PASS: mutation, household, tip, side, mutant-left. Queue dry-run ran (slow, 569 s). Open FAIL rows:
- selftest: `node tools/selftest-all.ts` not run on this head.
- docs: needs a doc directly under `docs/` (not `handoff/`) with "static review" and "pre-mortem" entries (reserve its number).
- build+queues: builds.json rows must name the lane, `<kind>.bodiless-sim-keep-1224`. Re-register the four files and repoint the queue.
- test-audit: save path touched (`CloudedSaveBarrier.cs`, `DesimSave.cs`), so a `saveMatrix` queue job must pin this lane's builds
  (save-matrix bundle-1105). Not written.
Also: review (ts3-rule-reviewer) not run; branch not pushed; `bugfix/ageup-flag-1223` changes repros.json, sites.json,
UnloadDesimTest.cs and build-fixes.ts too.

## Session 7: gate gaps (not run: selftest-all, gate-check, game, push)
- Merged `bugfix/followup-fold-selftests-1224` (fc738f4284). Doc `docs/1057-lost-sim-list.md` (static review, pre-mortem).
- Builds re-registered as `*.bodiless-sim-keep-1224-steam167` (ts3fixes rebuilt from the merge commit). Queue has reload, travel
  (`lostsim-travel-bp`) and `saveMatrix` jobs.
- Left: `selftest-all`, gate-check (record mutation again if it asks), rule review, push, queue run; decide review items 1 and 2
  of docs/1057.
- **For the merger:** `bugfix/ageup-flag-1223` changes four of the same tool files (`repros.json`, `sites.json`,
  `UnloadDesimTest.cs`, `build-fixes.ts`).

## Session 8: review items 1 and 2 of docs/1057 closed (not run: selftest-all, gate-check, bulk mutants, game, push)
- `LostSimCore.Step(.., held, ..)`, `LostSimCore.Refuses`, `LsRecord` moved above `HeldSaveEnd` in `DsBeforeSave` and returns the
  names to refuse for. Selftests green: lostsim 26 + 11, mutants 25/25; clearnpc (ask regex updated) 65/65, mutants 38/38;
  householdexempt, savebarrier, unloaddesim, waitinglocals, saveguard. `build-fixes.ts --tag lost-1224` compiles, refs clean.
- **Left:** register the new ts3fixes package and repoint `lostsim-census-smoke-1224` (the registered
  `ts3fixes.package.bodiless-sim-keep-1224-steam167` is from a06e6472 and LACKS both fixes); no queue job covers the refusal or
  the clouded-lot keep; no PLAN.md / ledger change.
- **For the merger, overlap with `feature/recskip-player-path-1224` (748a188299):** both edit `CloudedSaveBarrier.cs`,
  `CloudedBorn.cs`, `Instantiator.cs`. It was not touched here; this session's code edits are in `DesimSave.cs` and `LostSim*.cs`.
  Both add save-refusal paths: check that only one dialog shows and that the list refusal (`sLsRefused`) still wins its text.

Rule review of 81b4c3ba65: PASS. Open MINOR items, not fixed:
1. `DesimSave.cs` ~537: `sLsRefused` is not reset before the `sCn.Broken` early return, so old list text can replace `BrokenText`.
2. `DesimSave.cs` ~645: if `LsRecord` throws, only `hhLost` refuses; unknown-scope NPCs and earlier-listed household Sims do not.
3. `lostsim.cpp` `LsProbe` writes zero bytes, so a full disk passes it; `lostsave` then only tells the player.
4. PLAN.md not updated.

## Session 9: option B and minors coded; build registration and queue NOT done (context limit)
- Done: option B (docs/1057 "Decision 2026-12-24"); minors 1 (reset), 2 (throwing record also refuses for unknown-scope NPCs and
  earlier-listed Sims), 3 (`LsProbe` writes 64 KB); test ops `arm-nonative`, `arm-nolist`; repros `lostsim-nonative-bp`,
  `lostsim-nolist-bp`. `lostsim` selftest green (33 checks, 17 shapes, mutants); clearnpc, householdexempt, savebarrier,
  unloaddesim, waitinglocals, saveguard green (run before the last selftest-only edit). `build-fixes.ts --tag lost-1224` compiles.
- **Left:** `native/ts3native/build.cmd <out>` (lostsim.cpp changed) + native selftest; register asi, ini, fixes package, agent as a
  new `*.bodiless-sim-keep-1224b-steam167` set; repin `lostsim-census-smoke-1224` (version regex follows the new native build) and
  add two jobs for the new repros (copy job `lostsim-census`; logRequire `^ts3fixes: lostsim: no native, refused once` and
  `... no native, warned before` for nonative, `^ts3fixes: lostsim: save refused, list not writable` x2 for nolist, each with
  regexCases; drop the "noted/rebuilt" requirements that do not apply); queue dry run; PLAN.md (minor 4); ts3-rule-reviewer on the
  final sha. New repro steps are untested: check the second dialog arm and step order on the dry run.

## Session 10: NPC fix, native build, registration, queue done; rule review NOT done (context limit)
- Confirmed in code: an NPC-only loss without the native refused every game save (repair and clear need the native's safety copy).
  Fixed in 835f311e3f: with `clearnpc` on, such a save is written with a log line; household, past-household, unknown keep the refusal.
  docs/1057 updated. lostsim selftest 40 + 18, mutants 40/40; clearnpc, householdexempt, savebarrier, unloaddesim, waitinglocals,
  saveguard exit 0.
- Native `build.cmd out-lost` + its selftest: exit 0. Set `*.bodiless-sim-keep-1224b-steam167` registered (lineage
  `bodiless-sim-keep-1224`; fixes package from 835f311e3f, agent bytes same as before).
- Queue `lostsim-census-smoke-1224`: repinned, jobs `lostsim-nonative`, `lostsim-nolist` added; dry run 0 warn, 0 fail. Not run.
- Skipped: in-game check for gap 1 (harness cannot force a clouded home or de-sim hold); no in-game job for the new NPC-only path.
- **Left:** ts3-rule-reviewer pass on the branch head (81b4c3ba65 passed earlier; review `81b4c3ba65..HEAD`), PLAN.md (minor 4),
  selftest-all, gate-check, push, queue run.

## Session 11: rule-review findings 1 and 2 fixed; queue fixes, build and review NOT done (context limit)
- Fixed: (1) `LsHousehold` = `ClearNpcCore.NeedsCopy` (household, selected, past household, unknown) builds `atRisk`, so a past-household
  Sim without the native is warned once, then written. (2) `GoesOn(sLsWarned, atRisk)`: a new lost NPC does not warn again (only with a ready played store; without the ASI each newly lost Sim is refused once).
  Same class: `CnOn()` removed from the NPC go-on (with `clearnpc` off an NPC-only loss refused for ever without the native);
  a throwing `LsRecord` without the native refuses once, not for ever.
- Selftests on the new code: lostsim 40 + 21, mutants 43/43 (mutants revert each change and are killed; the new checks were not run
  against 6753849771 itself); clearnpc, householdexempt, savebarrier, saveguard, unloaddesim, waitinglocals exit 0.
  Source-shape checks only, no behaviour test of the game side.
- ASI absent: the save hook still runs (managed swap, `ApplyCloudedBorn` is unconditional) [verified, read]; `CbWorldLoaded` returns
  before the clouded task, so no clouded page-out claims. Far-scene / far-take gates do not test `CbLive` [inferred: claims possible,
  NPC only; a claimed NPC the player switches to counts as household].
- Still refuses every time (not changed): `DsHouseholdSave` or `DsBeforeSave` throwing on every save; `lostsimkeep` off without the
  native. Rodney to decide.
- **Left:** finding 3 (queue `lostsim-census-smoke-1224`: version and `kLostSimKeep`/`kRepairLostSim` read-back in the other four
  jobs; a distinct version string for the new build; `lostsim-nonative` must require the second save's line. `clearnpc: no native,
  cannot clear` is logged only for an NPC-only loss and `arm-nonative` makes the test NPC count as household, so expect
  `lostsim: no native, warned before` [inferred, confirm]); `build-fixes.ts --tag lost-1224`, register, repin, dry run; rule review
  of 6753849771..HEAD. PLAN.md is left for the merger.

## Session 12: re-review items closed, 1224c built and queued (not run)
- **Next, first:** Rodney decided 2026-12-24 (not started, context limit): when our own save check throws on every save
  (`DsHouseholdSave` or `DsBeforeSave`), refuse ONCE, then allow the next save. Same for `lostsimkeep` off without the ASI.
  - First throw: refuse, say our check failed and that the next save goes through but may miss a lost Sim; log exception type and stack.
  - Next save, check still throwing: write it, log one line. Never silent the first time.
  - Warned state resets on world load; a later save where the check works behaves normally (a newly lost Sim gets its own refusal).
  - A failed RecordSkip safety copy is unchanged: that save stays refused.
  - Behaviour tests that fail on the old code, in a pure core if possible. Then rebuild `ts3fixes.package`, register, repin.
  This replaces the "Still refuses every time" item of Session 11.
- MAJOR waived by the main session (no behaviour change): without the ASI the played store is never ready, so every Sim counts as
  household. "A new lost NPC does not warn again" holds only with a ready store. `NpcGoesOn` cannot fire with the ASI absent
  [verified, read: `CnPast` is non-null without a ready store]; it can with a ready store and no live clouding native (test fault).
- MINOR fixed (1370854811): a throwing `LsRecord` now names all of `risk` (`LostSimCore.Names`). Behaviour cases for past household
  only, household warned then new NPC (store ready / not ready) and the names; lostsim 49 + 22 checks, mutants 45/45; clearnpc,
  householdexempt, savebarrier, saveguard exit 0. The catch block in `DsBeforeSave` and the at-risk loop in `LsRecord` stay
  source-text checks only (the test rebuilds the at-risk list from the same `NeedsCopy` + `History`).
- Build `*.bodiless-sim-keep-1224c-steam167` (native 0.36.376-lostsim1224c, native selftest ok; ini and agent bytes = 1224b).
- Queue `lostsim-census-smoke-1224`: on 1224c, version and switch read-back in all five jobs; `lostsim-nonative` requires
  `lostsim: no native, warned before` for the second save [verified, read `LsRecord`]. Dry run 0 warn 0 fail, test-audit exit 0.
  `arm-nonative` keeps the ASI loaded, so no job proves the true no-ASI case.
- **Also left:** rule review of 6753849771..HEAD, PLAN.md (merger), selftest-all, gate-check, push, queue run. No runs of mine are alive.

## 12-24: throwing save check refuses once (WIP, not built)
- Done: `SaveCheckFault` + `Lists` (LostSimCore.cs); `DsCheckThrew` / `DsThrowCleanup` (DesimSave.cs); barrier catch; `lostsimkeep` off without the native warns once (LostSim.cs). Selftests lostsim, clearnpc, householdexempt, savebarrier, saveguard green.
- Allowed save after an escaped throw skips only the rest of DsBeforeSave: UhTick, household make pass, DvBeforeSave, SaveMake and rounds, CnPlan (a missed Sim). DhTick(true), stash settle, HeldSaveScan/End run again in DsThrowCleanup. A half done clear (sCn.Broken) stays refused. [inferred, not run]
- After a warned household-pass throw its members are not added to the lost list.
- TODO: new managed build (distinct version), register, repin queue lostsim-census-smoke-1224, dry run, test-audit, one ts3-rule-reviewer pass over 8d6cc73dc4..HEAD (the repeated refusal per newly lost Sim without the ASI is waived, unknown-counts-as-household).

## 12-24: review findings on 8cdf21ce1a fixed, 1224d built and queued (not run)
- Household-pass throw: `SaveCheckFault.NoteHousehold(LsRecordThrown)` notes the bodiless claims before `LsRecord`, on refused and allowed saves. `LsPass` walks every SimDescription, household included, so they are rebuilt at load unless away, no home lot here, or the lot is clouded / held (kept on the list) [verified, read]. Needs `lostsimkeep` and the ASI for the file.
- First throw on a travel, move or hold save: own notice (`kCheckWritten`); it does not count as told.
- Decisions in `LostSimCore.SaveCheckFault`, tested by behaviour. lostsim (67 + 30 checks, mutants 61/61), clearnpc, householdexempt, savebarrier, saveguard exit 0.
- Throw before the drain loop leaving a destroyed, undisposed Sim: no path found. Everything after a `Destroy` and before the drain is in try blocks except the loop condition (`DsDoomed`, `CanYield`) [verified, read; that they cannot throw is inferred].
- Build `*.bodiless-sim-keep-1224d-steam167` (native 0.36.376-lostsim1224d, version string only; build + native selftest exit 0; full package compile, refs 0 unresolved). Queue repinned, dry run exit 0, test-audit exit 0.
- Left: rule review of 8cdf21ce1a..HEAD (started, verdict in the session report), PLAN.md (merger), selftest-all, gate-check, push, queue run. Nothing run in game.
