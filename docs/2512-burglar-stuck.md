# 2512. Arrested burglar stuck when the police situation ends early (burglarstuck, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `burglarstuck` (tuning `kBurglarStuck`), default ON (it restores EA's intended behavior). Source
`mods/ts3fixes/src/BurglarStuck.cs`, check `Fixes.BurglarStuckCheck run|sweep|result` (`BurglarStuckChecks.cs`).
Counters 13260-13263 (13264-13269 spare).

## Cause [verified, decompiled]

- After a won fight and the arrest social, `PoliceSituation.ArrestBurglar.OnArrested` puts the burglar's situation in
  `BurglarSituation.WaitByCar`: autonomy off, broadcaster removed, walk to the police car; `OnRoute` only sets
  `HasBeenApprehended`. `WaitToBeApprehended` (set by the fight callback) is the same without the walk.
- Neither state has an alarm or an exit. Only `PoliceSituation.Leave` collects him: GoToPoliceCar, GetInCarPassenger,
  then `OnRoute` exits his situation and then the police situation. The sibling `WaitToBeFought` has a 30-minute lot
  check that leaves when no cop is assigned; these two do not.
- Every other end of the police situation skips that: "Ask to Hang Out" with the cop (`SetToSocializingState` ends the
  service and `Exit`s), the cop deleted or reset (`OnParticipantDeleted`), `Services` EndService paths.
  `PoliceSituation.CleanUp` only removes teen roles and destroys the car. The burglar stands at the curb with autonomy
  off for good; no situation overrides `OnReset`, so a reset does not help and the state is saved.
- `Leave.OnRoute` calls `Exit()` on `FindServiceSituationInvolving(burglar)` without a null check. When his situation is
  already gone it throws and the police `Exit()` after it never runs.

## Fix

1. Hook on `PoliceSituation.CleanUp` (EA's body runs first). If the cop held a burglar (`mBurglar`) whose situation is
   still in `WaitByCar` or `WaitToBeApprehended`, and no other live police situation holds him, EA's
   `BurglarSituation.SetToLeavingUnsuccessfulState` runs: the state EA uses for a defeated burglar. It returns the stolen
   goods and runs him off to the hideout (EA's own leave path, no teleport). A police `Leave` that collected him has
   already exited his situation, so the normal path is untouched.
2. Hook on `PoliceSituation.Leave.OnRoute`: when the burglar's situation is already gone, Leave's `mBurglar` is cleared
   first, so EA's body skips the dead `Exit()` and still ends the police situation.
3. Saves where he is already stuck: at world load (one task after `OnWorldLoadFinished`), every burglar situation in
   one of the two waiting states on a lot with no live police situation gets the same EA leave.

Burglars are never household Sims, and no player order is involved. Hooks and the sweep go in only when the switch is
on at load.

## Forced repro (not run yet)

Played household's lot, night, household asleep or away from the front:
1. `Burglar.Instance.MakeServiceRequest(home, true, Invalid, true)`, then a police request on the same lot.
2. Let the fight run, or force `PoliceSituation.SetToArrestingBurglarState(cop, burglar)` once the cop is on the lot.
3. When the cop's `Child` is `GoToCar` or `HangAroundBeforeLeaving`, call `ServiceSituation.SetToSocializingState(cop)`
   (the "Ask to Hang Out" result).
4. Off arm: 2 sim-hours later the burglar's situation `Child` is still `WaitByCar` and `BurglarStuckCheck run` says
   BROKEN. On arm: counter 13260 = 1 and the burglar's `Child` is `LeaveUnsuccessful` or his situation is gone.
5. Save case: off-arm save from step 4, load it with the switch on: 13261 = 1.

Committed proof: repro `burglarstuck-force`, queue `tools/harness/queues/force-burglarstuck-1221.json`.
The agent step `burglarstuck_force` arrests an NPC burglar with EA's own situation code, gives a second NPC the
police situation, and ends it with `Exit` instead of its Leave. Counters: would 14270 (switch off, burglar kept
waiting), fixed 13260 (13261 load, 13262 leave), errors 13263. Built from code, not yet run in game.

## Notes

- Not the same as `burglarfightspot` (docs/2162, FightBurglar.DoAssessment) or the burglar idle and alarm fixes.
- Behaviour on 4x or streamed worlds: per-situation work only; the load sweep is one pass over live burglar situations.
