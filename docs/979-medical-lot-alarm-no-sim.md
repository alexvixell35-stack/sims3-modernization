# 979. Medical.RemoveLotAlarm throws for a Sim with no Sim object

2026-12-04, branch post/career2-1204. `medalarmnull` (`mods/ts3fixes/src/Career2.cs`, rule `MedAlarmNullCore`,
default off, hook installed only when the package turns it on).
Proof status: **built from code, not yet run in game.** Rule checked offline (`node tools/selftest/career2/run.ts`).
The site was listed as a hazard in `docs/data/createdsim-unguarded-census.csv` (docs/349 section 3.2), reach not read then.

## 1. The bug [verified, decompiled 1.67]

With Ambitions installed, a doctor of level >= `kMinimumCareerLevelForEmergency` (tuned) has a `kEventSimMovedToLot` listener. On a community lot it
can set `mMedicalEmergencyAlarm`, a Sim-owned alarm (`OnTriggerEmergency`). `RemoveLotAlarm`:

    if (mMedicalEmergencyAlarm != kInvalidHandle) { OwnerDescription.CreatedSim.RemoveAlarm(...); handle = invalid; }

`OnTriggerEmergency` never clears the handle, and the listener clears it only on the next lot change of a selectable
Sim. So the handle stays set after the alarm fired, and after the Sim object (and with it the alarm) is gone.
`Medical.LeaveJobNow` calls `RemoveLotAlarm` after the base leave, the beeper and the journal. Leaving runs for Sims
with no Sim object: `SimDescription.Dispose` (`CareerManager.LeaveAllJobs`), `Urnstone.FinalizeSimDeath`, the world
builder's corpse path. With the handle set that is a NullReferenceException: `RemoveLotListeners` is skipped and the
caller's remaining teardown (in `Dispose`: `CareerManager = null` and everything after it) does not run.

Reach: a doctor that rolled an emergency alarm and was not moved between lots as a selectable Sim afterwards (the
household was switched away from, the Sim moved out), later deleted, culled or dead without a Sim object. No script
error with this frame in the run logs (docs/970); the test households hold no doctors of that level.

## 2. The fix

`ManHook` on `Medical.RemoveLotAlarm`. `MedAlarmNullCore.Remove(on, handleSet, hasSim)`: handle set and no Sim object:
the handle is cleared and EA's body skipped (the Sim-owned alarm went with the Sim object). Every other case runs
EA's body. Counters 7100 cleared, 7101 would, 7102 errors. Check: `MedAlarmNullCheck run|census|result` (census:
Medical careers, those with the handle set, and of them those with no Sim object).

## 3. Siblings

Rule `teardown-derefs-created-sim` (`tools/static/career2-siblings.semgrep.yml`): 1 hit in 8,134 files, this one.
The wider census of unguarded `CreatedSim` reads is `docs/data/createdsim-unguarded-census.csv`.
