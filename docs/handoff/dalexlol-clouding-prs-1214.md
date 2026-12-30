# Dalexlol's clouding PRs, 2026-12-14

Branch `bugfix/household-objects-1214`, from `bugfix/lot-race-1214` (1295f52e4). State: WIP. Nothing compiled, no selftest, no mutants, no game run.

## #1098, objects owned by the household: the gap is real [code read]

- `RcObjectsRefusal` has no owner check and `CldHeld` looks only at vehicles, also in `feature/chain-lots-1214` (a5cb08a00).
- EA sets the owner lot to the Sim's home when an object enters the inventory (`Inventory.SetLotOwner`). Moving it to another lot keeps that owner (`UpdateOwnerLot` acts only on an empty one). So a guitar put down on a park is recognisable.
- At the take-out the object is written to the lot's page and destroyed, and made again at the page-in with its id. By reading it comes back; that has not been run. It is lost if the page-in fails.
- The automatic take-out is on in `preview/far-sim-fs16`, `preview/clouding-1212e` and `preview/clouding-1214`. In v0.3.4 the take-out is off.

Their commit is 5ccf2913b (author kept). Conflicts were only in the switch list and repros.json. Their evidence: one PASS of `sv-cloudedownedhold`, which changes the owner field and asks the pick; no real take-out.

### Ours on top

- One rule, `CloudedCore.OwnedHold`: also holds for no owner lot, an owner lot that is an empty home, and a lot the household bought.
- `GraveHold`: the household's graves (`Urnstone.mOriginalHouseholdId`).
- Switch and active household read once per lot, not per object. The owner test is the last one per object in `RcObjectsRefusal`.
- It is asked in `CldHeld` (pre-check and take-out) and in `RcObjectsRefusal`, so more than once per take-out. For an object on its own lot it costs a type test and a field read. Not measured.
- No owner lot holds only in `RcObjectsRefusal`, not in `CldHeld`: at the load mark objects may not have started, and then every lot would stay in.
- 11 checks, 8 mutants, wiring lines in `householdexempt`, repro `cloudedownedhold-guitar`, queue `coh-1214a` (still has their build paths: repin).

### Part 2: things EA's owner lot does not show (994da1a27) [compiled for EA 1.69 and Steam 1.67, NOT run in the game]

What EA records: no general maker or buyer. Some classes keep one (inventions, paintings, nectar, trait chips). `Inventory.SetLotOwner` copies the container's owner, so a household thing put in a park's fridge becomes the park's.

`CloudedHouseholdMade.cs` remembers object ids in memory:

- (b), (c): everything that leaves the inventory of a household Sim or a shared household inventory (`ModGuard.cs` RemHook, needs `kCloudedModGuardG1`, default on).
- (a): everything on a foreign lot when a household Sim leaves it that was not there when the first one came. Spawner finds are left out. What NPCs left there during the visit counts as household.
- After a save that returned true the ids standing on foreign lots go to the played sidecar (`played.cpp`: `# own`, `# ownnhd <mark of the saved .nhd>`), never into the save.
- A load of a file with another mark has no whole record: a thing a Sim can carry, owned by its lot, not a spawner's and not in a bookshelf, holds the lot. No count of lots yet: needs a run or old census logs. If it holds nearly every community lot, narrow it further.

Cost: `OhRefusal` runs last in the pre-decide, before the freeze resets anything, and again in the step that writes, where it asks only objects that are new, or all of them if a household Sim put something down since (`sHmGen`). There is no yield between that second call and the write. `RcObjectsRefusal`, the take-out's `CldHeld` and the trigger's pre-check no longer ask. Keep ops (rabbit hole, houseboat) are asked only at the write, so after the reset step.

### Answered (second session, by reading; no code changed)

- **Is our handler saved? No** [verified, IL of the script DLLs]. `Sim.OnLotChangedEvent` adds to the static field `Sim.sOnLotChangedDelegates`, which has no `PersistableStatic` attribute. `PersistStatic.IsFieldSerializable` (SimIFace) takes only static fields that have it. Our own statics have none either, and the handler never yields, so no saved stack holds it. Checked on one build of the DLLs only. Still to build: `HmLoad` reads the attribute from the field and attaches only when it is absent; field missing or marked = no handler and the record never counts as whole. Put the answer in the `record` line and match it in the repro (the case).
- **Is the sim clock at load the one of the save? Probably, but it is not proof.** docs/370 sec. 153 relies on it for the born manifest. It cannot tell two saves at the same paused tick apart, or a restored backup. Decision: use the save's mark (`ClFileMark`, hash of the .nhd, docs/370 sec. 233). Design below.
- **Are the household Sims there when the record loads? Not certain.** Sims exist before the world-loaded event on a save load, but the active household may still be unknown there; then `UdPlayer` counts everybody. Design below.
- **Chain reservation after a refusal at the write: given back** [by reading, merged tree]. `OhRefusal` stands before `ChMayWrite`; the refusal sets `ans[0]` and ends the iterator; `RcOutIter`'s `finally` calls `ChOutStopped`, whose `PassWaits` is true only for "desim in flight", "far in flight" and "still leaves". Our texts hold none of these, so `ChLotBack` runs. No code needed on this branch. Add a check to `householdexempt`: the refusal texts hold none of the three, and, when CloudedChain.cs exists, the order and the `finally`.

### Design for the mark (written as below; tests in played-test.h, clouded-test.h, householdexempt "owned wiring")

- `savewrite.cpp` `SaveGameHook`: after `ClSavePost`, keep the path in `g_swDone` when the result is 0 and `SwMarkFile` gives one, else empty it.
- `clouded.cpp` `ClWhy`: for every save load note the source .nhd in `g_clLoadNhd`, before the `return 4` line (that line also leaves when SaveLoad is off). `ClSavedMark()` and `ClLoadedMark()` hash the two; the second empties its path. The retail half (`#else`, Steam 1.67) needs stubs that return 0.
- `played.cpp`: `ownend` without a number stores `# ownnhd <mark>` in place of `# ownat`; mark 0 (travel save, failed save) keeps the stored list as it is; a cut list stores 0. `ownsame` replaces `ownat`: stored mark not 0 and equal to the loaded file's. Update played-test.h. The slim worker rewrites only the ExportDB, so the .nhd is final here.
- `DisposeSpread.cs`: drop `hmTicks`, call `HmSave()`; same text in `householdexempt`. Replaced: the call now stands in `CbSaveHook.SaveGameHook`, see "Red tests" below.
- `HmLoad`: read the visits only when `Household.ActiveHousehold` is known, and again from `WbCompleteHook` after `sCbWorldStarted = true` (no sim time has passed). Not later: a late first look would count household things as already there. `HmSave` must then also settle a foreign lot that has no first look but has a household Sim on it.
- Known cost: after a travel save the record does not count as whole, so more lots stay in. The same on a first visit to a vacation world.

### Open doubts

- EA keeps object ids over a save by reading (docs/370 D1). Ids of objects made by script at load differ.
- Not covered: the household moved and another family lives in the old home.

### To do

1. DONE: attribute guard, mark, visits retry, compile. Old text: write the attribute guard, the mark design and the visits retry above. GATE-DONE is in sm-tm2.log now. Nothing on this branch was compiled: EA 1.69, then Steam 1.67, through capped.ps1 (references: assemblies-ea169 and assemblies-steam167 under game-copy, see cl-b.sh in the scratchpad). The chain branch was still fixing compile errors: it goes first.
2. Make `OhHousehold` return the reason (grave, recorded, unknown origin, no owner, household owner, empty or bought home) and add the op `census` to `CloudedOwnedHoldCheck`: community lots, out, held, whole, and lots per reason.
3. DONE: `cloudedcensus`: cases and mutants for `MadeHere` and `UnknownOrigin`. `householdexempt`: wiring mutants for the two `OhRefusal` calls, `HmTaken`, `HmSave`. The mutants in `recloudtrigger/run.ts` line 238 and `frozenpageout/run.ts` line 553 still hold `CldHeld(lot, hh)` without `, false`.
4. Run cloudedcensus, householdexempt, recloud, recloudtrigger, frozenpageout with mutants, and the native selftest.
5. Extend `cloudedownedhold-guitar`: (a) a thing made on the park while a household Sim is there, (b) a thing out of the inventory with the park as owner, as EA writes it for a household without a home, (c) a thing inside a container of the park, put there before the Sim comes, then an object of another family that may go, then save on a copy and reload with each household object there exactly once. The repro starts a born game (key `unsaved_`), so its record counts as whole. Entries before the sweep-* block. New queue household-objects-1214.json, dry run.
6. Add part 2 to docs/2016 and its index line.

### Test merge with feature/chain-lots-1214 (git merge-tree)

No text conflicts (7d2f1772b with f76ba6224). The merged code was not compiled. The first owner answer (pre-decide) comes before `ChBeginOut(lot)`, so a held lot reserves nothing; for the second one see "Chain reservation" above.

## #1094, #1095, #1096, #1097: not reviewed

Only title, commits and file list were read. No verdict and no help text for the two failing ones yet. Heads fetched as `refs/pr/<n>`. #1097 is stacked on #1096.

## Red tests (bugfix/household-objects-1214 after cb5d8835f): fixes written, NOT yet confirmed by a run

1. `recloud`, 1 mutant not caught ("lot-race: late counts from the deadline only"): a case was missing, its text had not moved. It is on the base 1295f52e4 too. The test line is taken word for word from 9065e3f02 (`RecloudTest.cs`).
2. Native selftest, `clouded-test.h` `g_clReq == 0x4F3A21 && g_clSetN == 2`: test code from the base (b51b33e8d, whose message says it was never compiled or run), not from this branch. By reading: the test had no world, so `ClFindLot` found no lot, `ClRowEnds` took the lot for gone and its row ended. That is the rule for a lot that is gone, so the product stays as it is. The test now has a small world holding both lots. The same fix is needed on feature/chain-lots-1214 and feature/chain-order-1214 (same test text).
3. `recloudtrigger` and `frozenpageout` ran WITHOUT their mutants: both need `--mutate`. The corrected texts are not proven until that run.
4. A save still running when `OptionsModel.SaveGame` returns: possible (docs/412 G1: a save that is not synchronous is only queued). The list then got no mark, and more lots stayed in after the next load. Now `HmSave` runs in `CbSaveHook.SaveGameHook` right after EA's write, the moment at which `ClSavePost` writes the clouded set's own list. Checks and three mutants in `householdexempt`.
   Open: on Save As, if `GetCurrentSaveGameInfo` still gives the old name at that moment, the old save's list gets the new file's mark until the key follows. Loading the old save then keeps more lots in (safe side).

Still to run, one at a time: native selftest (EA), fixes for EA 1.69 and Steam 1.67, `householdexempt`, `recloud`, `savebarrier`, `recloudtrigger --mutate`, `frozenpageout --mutate`, `cloudedcensus`, and the native mutants of the save mark and the lot race (8). Not ready to merge before that.

### Run results (42ce2fec8)

Green: native selftest (EA) with the save mark tests, native mutants 8/8, fixes for EA 1.69 and Steam 1.67, householdexempt 112/112, recloud 182/182, savebarrier 7/7, cloudedcensus.
Red, not looked into (nor whether the base has them): recloudtrigger 171 killed, 1 survived (survivor: "route cross: commit hold dropped", anchor text outdated); frozenpageout 299/300, anchor missing: "slice throw keeps the freeze". Not ready to merge.
