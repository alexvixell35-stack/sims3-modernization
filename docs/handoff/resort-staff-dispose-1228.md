# Resort staff: late Dispose lost the hire records (2026-12-28)

Branch `bugfix/resort-staff-dispose-1228` from a98043815. Follows `docs/handoff/resort-staff-1228.md`. Features stay ON.

## Cause
- `ScriptObject.Destroy` = `World.RemoveObjectFromObjectManager` + `Simulator.DestroyObject` [verified IL, 1.67 and 1.69].
  `Dispose` runs when `ScriptHost_ScriptTick` drains the pending list [verified disassembly, docs/361 sec. 5; not re-read here].
- So `ResortStaffedObjectComponent.Dispose` ran after the drop slice's `finally` had reset `sRsfDropping`: EA's delete
  ran for every staffed post of a re-clouded resort [inferred from the two lines above; not reproduced in game].

## Fix
- `KeepOnDispose(id)`: kept when the id is in the noted ids of any lot. Ids stay from the drop until a page-in or world quit.
- Whole page-in (`CiPageIn`): records of objects that did not come back are removed. Short or unjudged
  (`CiLotIn`, `CiUrnsBack`): nothing is removed; objects that are there leave the list, missing ids stay noted until a
  later whole page-in (retry or repair), else until world quit. A re-cloud keeps them (union).
- Broken drop (`RcDropThrew`): objects still in the world leave the list. Flush finishes the drop; quit clears.
- Harness records check also logs `resortstaff: posts ...` (per-post record/same) to ts3native.log.

## Limits
- A repair in a later session: the noted ids are not persisted and a partly loaded lot is not on the born list, so
  EA's staffing pass can delete the missing post's record after a reload.
- Object ids re-drawn while a lot is out would make a sale of the new holder keep a stale record (ids are reserved).
- Late Dispose while paused: ledger I-1213-8 (`docs/handoff/short-pagein-rootcause-1213.md:26`). The queue's 10 s wait relies on it.

## Short page-in without mark ids (checked, no code change)
- `ResortStaffCore.In` does forget such a lot (`ids == null` skips the short branch), so with no other lot out EA's pass
  (`Service.FindAssignmentForObject`, IL:2618812-2618826) deletes the hire of a post that did not come back [verified code].
- No loss from that: the post cannot come back in the same session. A short page-in is `rc -21` with a failed check
  (`CloudedBorn.cs:2465,2502`, `CloudedRecloud.cs:2466`): the lot is in for good. No retry (`CloudedRetryRefs.cs:141-147`
  treats -21 as done) and no repair (`CloudedSaveGuard.cs:566` "in already"). Failures that are retried are not -21, keep
  the lot out and never call `In`. A re-cloud writes live objects only [inferred]. So keeping the record is useless.
- Same for the with-marks branch: its "retry or repair" (above and the `In` comment) does not happen after -21. Harmless.

## Hired Sim replaced by `ValidateWorkersInternal` (IL:2619827, read only)
- It replaces a hired Sim not found or not in `mPool`; `ShouldSimBeRemovedFromService` (IL:403292) drops for age,
  non-service household or death. Clouding a lot changes none of these, played household or not: no [inferred].

## Open
ts3fixes builds with 1.67 and 1.69 references; resortstaff (24/24 mutants), householdexempt, recloud, saveaudit run. Then gate, build registration, queue run.
