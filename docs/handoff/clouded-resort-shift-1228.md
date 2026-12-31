# Resort staff on shift may leave a far, unseen lot

Branch `feature/clouded-resort-shift-1228` from 26d9c683d. 2026-12-28. **Built, NOT compiled, selftest NOT run, no game run.**
S = `Sims3GameplaySystems.il`, EA 1.69 (`game-copy/il-ea169`). 1.67 not compared.

## Question 2: EA does not staff too early [verified by reading 1.69 IL]

- `Services` task runs `Service.Simulate` (S:402418) then `CheckForAssignment`, `ResortWorker.FindAssignment` (S:2618616), over a copy of the records.
- `FindAssignmentForObject` (S:2618800): object missing = record removed (the record fix keeps it). With an active household that does not own the lot,
  it needs a selectable Sim on the lot or in the object's `ReferenceList` (S:2618900, S:2619991), else EA's `EndService` and no staffing.
- So for a lot we may cloud (not the household's, no household Sim there) EA never staffs again: not before the page-out, not while out, not after
  page-in. EA itself ends such a shift. Nothing to block, nothing to undo. A cancelled clouding resumes by EA's own pass once a selectable Sim is there.
- With a selectable Sim there again: one worker, the record's `DesiredSimDescriptionID`, then `Situation` set and `IsServiceAssigned` stops a second one.
  [inferred: if the old body is still leaving then, `FindSimForAssignment` could pick a second Sim; household case only.]
- A selectable Sim that only references a post: EA staffs again, the per-Sim "came back" rule holds the lot.
- Charge: hire cost is 0 (S:2618530 call with 0); leaving calls `ChargeForService`, which charges only an active effective household: never here. [verified]
- No tower: `LeaveLot` null check (S:394647) goes to `OnEnterFailed`, then `Exit`; `ServiceSituation.CleanUp` fades out a service NPC without a virtual home,
  else `MakeSimGoHome`. [verified; that `mDestroyWorkerOnExit` stays true for `SetToLeave` is inferred from `EndService` being what clears it]
- A worker from a non-service household stays on the lot: the lot stays loaded ("leaving by itself").

## Built

- `HeldSimsCore.Resort(fixReady, activeOwns, state)`: leaves only from `Working` or `RouteToLot`2`; no fix, own or unknown household, derived class, other state = hold.
- `CloudedOtherSimsHeld.cs`: `static partial void OsResortFix(ref bool ready)` (false without the fix), exit by `OneShotFunctionTask(sit.SetToLeave)`,
  "came back" key per Sim for resort staff (per lot would have held the colleagues for a day). Household test is the existing `CqHousehold`, asked first.
- Time limit: no timer of its own; the lot is held as long as the worker is on it.
- Selftest rows, `SHAPE` rows and mutants in `tools/selftest/cloudedheldkinds`.

## Left

- Compile both versions, run `cloudedheldkinds --mutate`, `othersims`, `householdexempt`.
- Join, in `CloudedResortStaff.cs`: `static partial void OsResortFix(ref bool ready) { ready = RsfOn() && <both Patch calls applied>; }`.
  Check `RsfEndShift` at page-out: our exit leaves `WorkerInfo.Situation` set, so EA's next pass may call `SetToLeave` once more (seen as harmless, not tested).
- `kCloudedOtherSimsHeldKinds` still lists `resortstaff` (held back) until the game proof, so behaviour does not change yet.
- The record fix's handoff says removal in the id overload breaks `FindAssignment`'s pass: it enumerates a copy (S:2618616), so it does not.

## Merge order

Record fix (`bugfix/resort-staff-1228`) first, then this branch. `git merge-tree` of the record fix onto 26d9c683d
conflicts in docs/51, docs/index.md, `CheckLiveMap.cs`, `CloudedRecloud.cs`, `CloudedSaveBarrier.cs`, `Fixes.cs`,
`repro-loop.ts`, `repros.json`, so it was not merged here.
