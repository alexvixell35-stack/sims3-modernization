# resort-staff-1228: hired resort staff lost when the lot clouds

Status 2026-12-28, second session: fix, selftest and wiring built (see "Built"). Proof job (repro + queue) NOT written. No game run.
Branch `bugfix/resort-staff-1228` from 26a98e8d4. Applies to every resort, household-owned included.

## Fault (static reading, not seen in game)
`ResortWorker.mWorkerInfo` (key = object id, saved with the game) holds the hired Sim and the uniform of each staffed object.
Both ways in end in the private `ResortWorker.UnregisterObject(ObjectGuid)`, which runs `EndService` and removes the record:
- cloud-out: `RcSliceTick` `g.Destroy()` -> `ResortStaffedObjectComponent.Dispose` -> public `UnregisterObject(GameObject)` -> private one.
- lot left out: `FindAssignmentForObject` calls the private one directly when `GameObject.GetObject` answers null.

At page-in `RegisterObject` adds an empty record only if the key is missing. `EndService` clears only `Situation`,
`CurrentSimDescriptionID` and `CurrentShift`; hired Sim and uniform fields stay [verified in IL]. So a kept record needs no refill.

## Gate 1: is the active player's own resort hit? No [verified by reading, except as marked]
- `RcFacts` (CloudedRecloud.cs:489, :510) -> `CldFacts` -> `HouseholdProperty = HhDeedHolds(active household, lot)` (CloudedCensus.cs:399).
- `HhDeedHolds` (HouseholdDeeds.cs) walks all of `RealEstateManager.AllProperties`, no filter on type, so venues count; no household or a throw = yes.
- `RecloudDecide` (CloudedCore.cs:610) refuses on it. The world-load mark keeps it too: `RzResortFact` (CloudedResort.cs) uses `FindVenueProperty`.
- Not read: the bodies of `CloudedCore.DeedLot` / `DeedHolds`. No game run.
- Hit: a resort of another played family, and one that is out at the moment the player buys it or switches to its owner.

## Gate 2: does a staffed object keep its object id? Yes by the docs, not proven for staffed objects
- World-file page-in: the stream create restores the stored id [verified, docs/370 sec. 65.1].
- Page-out then page-in: same stream path, marked [inferred] in docs/370 sec. 65.2; the harness comment in CloudedRecloudTrigger.cs (`RtCounts`) says ids are kept.
- Exception: an id collision. `CiResPageIn` (CloudedIdentity.cs) gets old -> new pairs; the staff record must move with those pairs.
- Staffed owners: `BarAdvanced.ResortStartup`, `ResortFoodStand.OnStartup`, `ResortFrontDesk.OnStartup` (Objects dll).

## Proposed fix (design, not built)
1. New file `CloudedResortStaff.cs` plus a pure core. Patch the private overload with the `Type[]` form of `Patch` (example: DoorGen.cs:90), because a public overload with the same name exists.
2. Keep the record (run `EndService` only) when the call comes from our own drop, or when the object is not found and its id belongs to a lot that is out. Else EA's body.
3. Trap: a sale on a loaded lot also passes through `Dispose`; whether `GetObject` already answers null there was not read. A rule of "object not found and some lot is out" could therefore keep a sold object's record. Tell the two routes apart, for example by also hooking the public overload, which only `Dispose` calls.
4. Lot of an id: `RcLot.Dropped` for paged-out lots, `sCiMark[lot]` for lots left out at world load (both hold object ids). This may close the notes' open point that route 2 cannot name the lot. Not checked: how `sCiMark` is filled, what it holds after a save made while lots are out, and what it holds with the identity switch off.
5. After a successful page-in only: move records by the collision pairs first, then run EA's body for ids of that lot that did not come back. After a failed page-in keep everything. `RzCatchUp` is called from `CbVenueReplay`; check that both page-in paths reach it before using that spot.
6. Saved stack: `EndService` calls `ServiceSituation.SetToLeave`, not read; if it can yield, our hook frame could be in a save. Settle this before building.

## Built
- Gate: can `SetToLeave` sleep? Treat as yes. `ResortWorkerSituation.SetToLeave` -> `SetState(LeaveLot)` -> queues an interaction; no sleep in these bodies, but the queue insert sends an event whose listeners can reach `Simulator.Sleep` [verified as a static call path by name in the 1.69 IL; inferred that it ever happens live].
  So `RsfEndShift` does EA's `EndService` itself, with `SetToLeave` in EA's `OneShotFunctionTask` (delegate on EA's object, none of our methods on that stack). A sale also takes this way: the Sim leaves one task step later than in EA.
- `ResortStaffCore.cs` (pure), `CloudedResortStaff.cs` (hooks). Replaces design points 2 to 5:
  - Object overload (only `Dispose` calls it): keep only while our drop of that lot runs and the id is in its list. A sale deletes, whatever lot is out.
  - Id overload (staffing pass): object not found and any lot out = keep. The lot need not be named, so the content of `sCiMark` does not decide this.
  - Page-in: `RsfMove` with the collision pairs, then `RsfPageIn` removes records of that lot's ids whose object is missing. Called from `CiPageIn`, `CiLotIn` (only when `LotIn(rc)`) and `CiUrnsBack`. A failed page-in keeps everything.
  - An orphan of a lot without a mark list stays until no lot is out, then EA's next pass deletes it.
- EA detail: `FindAssignment` enumerates the records while the id overload removes one, so a removal there breaks off that pass (static reading). `RsfPageIn` removes outside the pass.
- Switch `cloudedresortstaff` (`kCloudedResortStaff`), default on: it is a Clouding fix; off = EA's delete, the control arm. Session harness op `resort-staff` (next to `resort-own`) lists every record.
- Selftest `node tools/selftest/resortstaff/run.ts --mutate`: 19 of 19 mutants killed.
- Compile script, both versions: `_selftest-logs/resort-staff-1228-build.sh` in the worktree root folder. Result: 1.67 and 1.69 both without compiler errors after the last code change.

## Static review and pre-mortem
- EA's pool clean-up does not drop a hired Sim because the lot is out [verified in 1.69 IL]: `CheckIfSimsShouldBeRemovedFromPool` -> `Service.ShouldSimBeRemovedFromService` (no override in `ResortWorker`) reads only days before aging, age fit for the service, service NPC household and death style. No lot, object or CreatedSim read. It drops the Sim for the same reasons on a loaded lot; then `ValidateWorkersInternal` writes another `DesiredSimDescriptionID` and leaves the uniform fields. A Sim not in the pool is replaced too.
- A save made while a slice is half done: the save flushes the slice first (existing rule), not re-read here.
- A `CbFinish` that ends in "judge-late" reaches `CiPageIn` or `CiLotIn` later; until then the lot counts as out and records stay.
- The delete of a lot's record depends on `GameObject.GetObject` right after the page-in; an object that comes in later than the check would lose its record.

## Harness ops for the proof job (built, NOT compiled or selftested yet)
All are `reflect_call` of `Ts3Fixes.Fixes.CloudedBornCheck` with one string argument, as `resort-own`. `post` = `bar`, `desk`, `stand` (lowest object id of that type among loaded records) or `0x<object id>`. Test world only.

| Op | Does |
|----|------|
| `resort-hire:<post>:<sim>:<uniform>` | EA's `ResortWorker.SetWorker` + `SetAssignedWorkerUniformForObject`. `<sim>` = `#<n>` (index in EA's `GetHireableSimDescriptions`, a random subset, so use n >= 1 for a Sim that is not first) or `0x<sim description id>` (must be in the service pool). Refuses household, selectable, household-less Sims. |
| `resort-pass:<post or 0x lot id>` | EA's `ResortWorker.FindAssignment` once (global, staffs at most one object per call [inferred from IL]); report for that lot, also while out. A post name means the lot of that hire. |
| `resort-sell:<post>` | `GameObject.Destroy()` on the loaded object (that a real build-mode sale takes the same `Dispose` route is [inferred]). |
| `resort-staff` | as before, lists every record; the answer now also ends with the hire segments. |

Result lines (ids are 16 hex digits; also written to the log):

    resortstaff: hire post=desk id=0x… lot=0x… sim=0x… was=0x… uniform=1 ok=True
    resortstaff: pass lot=0x… records=3 removed=0 staffed=False threw=0 | post=bar record=True same=True found=False working=False | post=desk record=True same=True found=False working=False | post=stand record=True same=True found=False working=False
    resortstaff: sell post=desk id=0x… lot=0x… record=False found=False
    resortstaff: on=True records 3 lots-out 1 kept 3 moved 0 gone 0 | post=bar record=True same=True found=False working=False | …
    resortstaff: hire REFUSED object not found post=desk
    resortstaff: hire REFUSED sim not found #9
    resortstaff: pass REFUSED lot not found desk

Per record the pass also logs `resortstaff: pass-record id= lot= record= hired= working= was= found=` (lot 0 = not loaded and not hired by the op).

- `record` = the record exists; `same` = hired Sim and uniform are what the op set; `working` = that Sim is on shift.
- The hires are kept in the mod's memory: over a world load in the same game run, not over a game restart.
- Switch off (control arm): expect `record=False` after the drop or pass; `removed` > 0 and `threw` > 0 are possible.
- If `FindAssignment` sleeps (creating a Sim on a loaded lot), `reflect_call` may answer `threw …`; then use `reflect_call_async` [untested].
- No rows in `docs/data/gameplay-preconditions.csv`: that file lists agent commands, and these are arguments of `reflect_call`.

## Left
- FIRST: compile (`_selftest-logs/resort-staff-1228-build.sh`, one folder above the worktree) and selftests `resortstaff` (also `--mutate`) and `householdexempt` (one new site added to `sites.json`). Held back: quiet window for a freeze measurement, 2026-12-28.
- Step 4: agent step, repro and queue. Proof job: Island Paradise. Buy a resort, hire a named Sim who is not first in the list on desk, bar and food stand, set a uniform, make another family active, page out, assert the records (op `resort-staff`), run `FindAssignment` while out, page in, assert; then page out, save, load, `FindAssignment`, page in, assert. Control: `cloudedresortstaff` off must FAIL. Negative: sell a staffed object on a loaded lot, its record must go.
  Ops: see above. `fix-repro-check.ts` has a placeholder line for the switch: replace it.
- PLAN.md, fix ledger, docs/51, docs/index.md and registry: not updated. No selftest-all, gate, build registration or push (lane rules).

## Proof job (written 2026-12-28, third session; NOT compiled, dry-run or run)
- Repros `resortstaff-{smoke,keep,off,sell}-ip` in `tools/harness/repros.json`; queue `tools/harness/queues/resort-staff-1228-ea.json` (est 8, 14, 9, 8 min).
- New C#: ops `resort-out` / `resort-in` (first resort lot), `resort-pass` reports `held=N`, posts `bar`/`desk`/`stand` are looked up on the first resort only.
- To do: compile; selftests `resortstaff` (+`--mutate`), `householdexempt`; `fix-repro-check.ts`; build and register `fixes.resort-staff-1228` (queue name `ts3fixes.package.resort-staff-1228-ea169`); queue dry run; then PLAN.md, fix ledger, docs/51, docs/index.md.

## Rerun 3 result (2026-12-30): HOLLOW, this fixture cannot page the resort out
- Job `resortstaff-keep`, 7 page-out walks on Sparkling Sands (`0x08F30052DC063AB0`): 3 `walk stale` (Sim near / route end changed), 1 `a route ends on or crosses the lot (household: Malala Sayah reach)`, 3 `pinned: rabbit hole` [verified, job native log].
- `pinned: rabbit hole` is the last check (`CloudedRecloud.cs` `RcObjectsRefusal`, `RecloudCore.PinReason`), reached after the household, Sim and route rules pass. Waiting, a far household or a quiet hour cannot lift it. Guest check-ins (0), staff and hire records did not refuse.
- Born path: the second new game had the three staffed resorts loaded at `resort-own-staffed` (no `own waiting` line), so a reload is no page-out either [inferred for the reason].
- Only Sparkling Sands has 3 staffed posts (La Costa Verde 2, Hobart's Hideaway 1). No rerun is queued: it would be HOLLOW again. A test needs a staffed resort with no rabbit hole (player-built fixture, or a 1-post harness variant after checking Hobart's for a rabbit hole).
- Open product question: a resort lot with a rabbit hole never re-clouds, so there the fix matters only if the lot is born clouded.

## Rerun 4 (2026-12-30): 1-post resort without a rabbit hole, NOT RUN
- Hobart's Hideaway (1 post) and La Costa Verde (2) pin on a rabbit hole too, La Costa also on a role giver [verified, `cloudedborn: refused ... pins:` native-log lines]. So no Isla Paradiso resort ever clouds, neither born nor re-clouded, while `[Clouded] RabbitHoleCloud=0` (the shipped value).
- Can a resort cloud in play: yes, one without a rabbit hole (a player-built one), not owned by the active household (`HhDeedHolds(active, lot)`, CloudedCensus.cs:399), no guest check-ins (CloudedResort.cs `RzResortFact`), `kCloudedResorts` on [verified by reading]. So the case tested is a player's own resort after a family switch.
- New op `resort-own-free` (CloudedResortStaff.cs): takes the staffed resort with the fewest posts (Hobart's), destroys its rabbit holes, buys it. `resortstaff-keep-ip` hires one post (#1, uniform 1); the record read-back (same Sim and uniform, record created empty otherwise) tells kept from newly hired. `resortstaff-{smoke,off,sell}-ip` still need 3 posts and stay unable to page out.
- Queue `release-resortstaff-rerun4-1230-ea` (fixes `ts3fixes.package.resortstaff4-1230-ea169`, est 13 min, timeout 39): dry run OK, resortstaff, repro-wiring and queue-wiring selftests pass. Needs a new gate. `householdexempt` selftest FAILs on a pinned site in CloudedIdentity.cs, a file this change does not touch (135/135 mutants killed).
- Hollow or FAIL risks: Hobart's never passed the later `rcheck` steps in a run (only the rabbit hole is known); destroying the rabbit hole may raise script errors (`scriptErrorsMax: 0`); staff or guests near or on the lot can refuse the page-out.

## Rerun 5 (2026-12-30): audit fix on rerun 4, NOT RUN
- Rerun 4 audit (FIX FIRST): the 20-line "kept" log cap and the `held=` counter were shared by all resorts [verified by reading]. Now the harness-hired posts count separately (`sRsfHeld`).
- `resortstaff-keep-ip`: page-out `maxS`/`sameMaxS` 300, `retryOn` 290; cleanup prints `recloud-poll` (the refusal reason) on fail.
- No earlier wrong-lot stop added: a pin is judged only after the family switch, so the first page-out step is the first reliable point [inferred].
- Queue `release-resortstaff-rerun5-1230-ea`: `ts3fixes`, `ts3agent`, `ts3native.asi` `.resortstaff5-1230-ea169` from `8cf46a8848`, ini `release-queues-1230-ea169` (native source unchanged since it). Selftests resortstaff and householdexempt pass. Needs a new gate.

## NRaas empties or disposes the staff of a resort that is out (2027-01-01, Steam 1.67, PASS)
- Cause [verified, decompiled Register and Overwatch]: NRaas takes a post that is not in the world for a deleted one. Register's
  `ServicePoolCleanup` disposes the hired Sim as "Too Many", and every NRaas Sim disposal swaps his record for an empty one. EA's next pass hires
  a stranger. Seen in game: `hired=...DCC0 uniform=1`, then `hired=0 uniform=-1`, then another Sim.
- Fix (`CloudedResortStaff.cs`): the record of every post that is out is remembered (`sRsfRec`) and put back on a staffing pass, a move and the
  page-in. `Service.IsSimAssignedTask` answers yes for a Sim hired for a post that is out, so Register leaves him alone.
- `resortstaff-keep-ip`: the page-out waits up to 1200 s (guests and visitors on the lot refuse it), the game is paused while the lot is out (a
  visitor paged it in after 10 s), NRaas Register's clean-up is called twice while the lot is out (skipped without NRaas), and the post is hired
  again after the load.
- Why hired again: Overwatch's `CleanupServicePools` empties every record with nobody on shift at each world load, on loaded lots too. That is not
  clouding. It has its own fix on `main` (PR #2411, `staffkeep`).
- Result: all steps PASS. Same Sim and uniform while out, after the page-in, and after save and load. The job itself is marked FAIL for one
  script error file: an NRaas ErrorTrap correction list of destroyed doors, without an exception.
- Not tested: EA 1.69; a resort that is already out when Overwatch's load step runs; bar posts as the post under test.
