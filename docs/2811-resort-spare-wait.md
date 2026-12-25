# 2811: wait one pass for the leaving resort worker (`resortsparewait`)

2026-12-22. Built from code, not run in game. Lead B5 of the 12-22 resorts research. Improvement beyond EA's code.

## Cause [verified, decompiled Sims3.Gameplay.Services.ResortWorker]
- Each staffed object keeps a desired worker (`WorkerInfo.DesiredSimDescriptionID`). When its service ends (shift end, the household
  leaves the NPC resort, `EndService`), EA calls `SetToLeave`; the worker walks off and its `CreatedSim` exists until it is gone.
- `FindAssignmentForObject` takes the desired worker only when `!IsSimAssignedTask(sd) && sd.CreatedSim == null`. While the worker
  still walks off, that fails, no worker is working the object, so `FindSimForAssignment` hires a spare from the pool.
- The next pass the desired worker is free again: `info.Situation != null`, the spare is assigned and is not the desired one, so EA
  calls `EndService` (spare sent off) and hires the desired worker. A spare walks in for one pass only to walk out.

## Fix (`resortsparewait`, default ON)
- Hook on `ResortWorker.FindAssignmentForObject` (`ResortSpareWait.cs`, `RswHook1438`), installed only when the switch is on at load.
- The case: EA's gates hold (object in world, current shift, open resort, owned or visited lot, no moonlighting Sim), nobody works the
  object, the desired worker is in the pool and its `CreatedSim` is on this object's lot. Then the call returns false once (the object
  waits this pass). Counted per object: on the next pass EA's code runs as it is (spare hired if the desired worker is still there).
  So no object stays unstaffed longer than one pass; the wait entry is dropped as soon as the case no longer holds.
- Any gate failing, a desired worker off the lot or of the active household: EA's code, unchanged. No tuning changed, no teleport,
  no player order touched.
- Default ON (user rule 12-22). Risk checked: at most one pass (about 25-30 sim-minutes) without a worker for that object, which EA's own
  flow has anyway between the spare and the desired worker; never more.

## Efficiency
No separate switch. The waste in `FindAssignmentForObject` (lot walk for a selectable Sim per object, repeated `SimDescription.Find`)
is P1's (`resortstaffpass`, other branch). This hook's own test does the cheap checks first (desired id, `CreatedSim`, pool) and walks
the active household's Sims instead of the lot.

## Counters (`docs/registry.md`)
30210 would (switch off: spare hired while the desired worker was on the lot leaving), 30211 fixed (one pass waited),
30212 fallback (waited already: EA's hire), 30213 errors.

## Repro `resortsparewait-force` (queue `tools/harness/queues/force-resortsparewait-1222.json`)
Isla Paradiso (`Baseline-IP-Spring`), 10:00. SIMULATED, agent step `resortsparewait_force`: one command puts a free Sim of EA's worker pool on a
resort lot (the worker who is leaving; his lot is entered by hand), makes him the desired worker of one object without a worker, enters the lot
as owned and calls EA's `FindAssignmentForObject` twice; object and deed are put back. Off: spare in pass 1, `verdict: BROKEN`, would 30210 up. On: pass 1 waits, pass 2 staffs (fallback),
`verdict: FIXED`, fixed 30211 up. Errors 0. Check `Ts3Fixes.Fixes.ResortSpareWaitCheck run|result`.

## Overlap
P1 `resortstaffpass`, A1 `resortstaffimmediate` and B1 `resortstaffall` (docs/2807) hook the same `ResortWorker` methods on other
branches; swaps chain and this hook calls the body under it unchanged outside its one case.

## Unbounded worlds
Per object, no world-size constant; the wait table holds at most one entry per registered object (cleared past 512).
