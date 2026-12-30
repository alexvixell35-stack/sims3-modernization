# Household wishes, opportunities and jobs on clouded lots (2026-12-13)

Branch `bugfix/household-wish-load-1213` off `merge/integration-1212e` @7d3a8240c. Switch `householdtargets` (`kHouseholdTargets`, on). Compiled (Steam), one selftest run, NOT RUN in the game, not registered, not gated.

## Findings
- World-file load (new game, first visit): the household is unknown at the mark. Home-capable lots wait for the second mark; no wish exists yet in a new game. A first visit with a carried opportunity was not traced.
- Object wishes: `ActiveNodeBase.NodeSubject` stores only an ObjectGuid (`mObject` looks it up). `ActiveDreamNode.cs:1763` drops the wish when the object is missing, but also when `GameObject.IsObjectValidSubjectForHouseholdDnP` (`GameObject.cs:7837`) is false: only objects on the household's home or in its inventories or hands are valid. The home is never clouded, so these are protected [verified]. Sim wishes hold a SimDescription id, not a lot.
- Save load (real gap): `CslStage` (CloudedSaveLoad.cs) listed lots for the next load without asking the household walk, so the lot of an opportunity target could be out at load. `OpportunityManager.cs:3257` removes an opportunity whose target is null after travel [verified in source]; whether another reader does so after a plain save load is not traced.
- Re-cloud (real gap, small): the household walk (`RcReacher`) did not follow `NodeSubject.mObjectId` or `SourceOrTargetInfo.ObjectId`.
- Work push (real): `GwSkip` returned before EA's push while the job was parked, so the stand-in (`RhHhStandIn`: page in, wait, then go) was never reached.

## Built
- `HwIdLot`: ids in household wishes and opportunities add their lot, in all household walks.
- `CslStage`: a lot the household walk reaches is not listed; unknown household or incomplete walk = no new lot listed. The refused mix shows `household target N`.
- `GoToWorkStaleHook`: a parked household job (`RhHhParkedOcc`) is pushed.

## Second pass (b95c0c5a1)
Review faults, fixed:
- `gotoworkstale` compared the career with `SimDescription.Occupation` (= `CareerManager.mJob`). A school is `CareerManager.School`, and `School.cs:1361` sets the same go-to-work alarm for a child without a school bus, so every such push was skipped, lot in or out [verified in source]. Older builds with the switch on have it too.
- A push while the wait for the lot was queued added a second wait (EA's check sees only its own work interaction). Now skipped.
- A household career held outside the manager (game-day ProSports at load) was judged as left. It is put back first.
- The rule is `CloudedRhHouseholdCore.WorkPush`; the push stays one per alarm, so it cannot repeat. Day off, holiday, leave, vacation: EA's own test (`IsAllowedToWork` / `ShouldBeAtWork`) runs on the wait too, and drops it as in vanilla; the lot may page in for nothing. Fired or retired: not the owner's career, no push. Lot in: EA's path, unchanged.
- The stand-in serves parked NPCs too (docs/370 sec. 159), not only the household; their lot is in the same window rule.

Traced:
- Job change: the old career's alarm is skipped; the new one is judged by itself. Shift change after a load: EA's stale alarm pushes at the old hour and EA's test drops it, as in vanilla [inferred].
- Load inside the window: the go-to-work alarm is `AlwaysPersisted`, the career is parked at the fixup, the window rule pages the lot in, the alarm gets the stand-in [verified in source, not run].

Detection: `household-miss: work|school lost to a lot that is out sim=... start|ceiling`, forbidden in all queues (NEVER_LOG). Logged by the running wait only: it began in time and the shift started while the lot was out, or the 5 min ceiling passed. A late or cancelled trip does not log.

## Left
1. Detection for a wish or an opportunity: NOT built. It needs a record object id -> out lot at the removal (`ActiveDreamNode.cs:1763`, `OpportunityManager.cs:3257`): a missing object alone also happens in vanilla. `HwMiss` and the NEVER_LOG row already take these kinds.
2. Carried lots (`CarryStage`, called before the new check in `CslStage`): not fixed. While the lot is out `GameObject.GetObject(id)` is null, so `HwIdLot` cannot name it either; the same id -> lot record solves both.
3. Homework and a first visit with a carried opportunity: not traced.
4. A push skipped or a wait refused for another reason than the lot is not logged.
5. Read `household target N` from the first run with a save. Build registration, queue, gate.

Pre-mortem: the household walk reaches more lots than expected, so many stay loaded at the next load; a walk past its 60000 node cap lists no new lot; children without a bus now go to school, more than in earlier runs.
