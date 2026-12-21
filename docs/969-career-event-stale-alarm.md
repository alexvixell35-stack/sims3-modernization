# 969. ceventstale: a career event alarm outlives the career

2026-12-04, branch post/cevent-1204. Status: **built from code, not yet run in game.** Default off. Offline proof:
`node tools/selftest/cevent/run.ts`, `CEventStaleCheck run` and `census` (repro `ceventstale-check`).
Source: `mods/ts3fixes/src/CEventStale.cs`, rule in `CareerEventCore.cs` (`CEventStaleCore`). Counters 7040-7043.

## 1. The bug [verified, decompiled 1.67]

- `CareerEventManager.RollForEvent` (from `Career.StartWorking`) puts up to two alarms on the Sim: the day's rolled event
  (`mAlarmHandle` -> `RunEventDelegate`) and the sure-shot event (`SureShotEventAlarmHandle` -> `SureShotEventDelegate`),
  both `AlwaysPersisted`, each due some hours later the same work day.
- They are removed in `ClearEventManagerAtEndOfDay` (end-of-day handler, `SetLevel`) and `CancelAllActiveEvents` (the Sim
  stops being selectable). `Career.LeaveJobNow` (quit, fired, retired, transferred, graduated, school changed) removes
  neither, and sets `CareerLoc = null`.
- Both delegates start with `IsValidToTriggerCareerEvent`:
  `if (Career.IsAtWork) return Career.CareerLoc.Owner.RabbitHoleProxy == createdSim.RabbitHoleCurrent;`
  `IsAtWork` is a flag that only `FinishWorking` clears. A job left from inside `WorkInRabbitHole` is deferred until
  after `FinishWorking`, but `School` is not (`Career.LeaveJob`: `if (!(this is School) && ... is WorkInRabbitHole)`), and
  any direct `LeaveJobNow` caller is not either. A school left during class with an event pending throws a
  `NullReferenceException` in the alarm callback.
- In every other case the callback of a career the Sim no longer holds stays armed, and only that `IsAtWork` flag keeps
  its reward, choice dialog or opportunity offer away from the Sim.

## 2. Evidence

Code only. 0 script errors with a `CareerEventManager` frame in the run logs (docs/966 counted 0 career frames in 1,195
runs; the test households hold few school-age Sims with events pending at a school change). `CEventStaleCheck census`
counts, in a loaded world, event managers of careers that are not held or have no place of work, and those whose alarm
handle is still set; not yet run in game.

## 3. The fix

Before EA's body of either delegate: when the career is no longer the Sim's occupation or school, or has no
`CareerLoc` / `CareerLoc.Owner`, the alarm is dropped, the manager's other event alarm is removed from the Sim, both
handles are set invalid and the selection is cleared (EA's `SelectedEvent = null`). A held career with a place of work
runs EA's body unchanged: no chance, reward or timing changes. Hooks are installed only when the package has
`kCEventStale` True.

| slot | meaning |
|---|---|
| 7040 | stale event alarms dropped |
| 7041 | would have dropped (switch off at run time; EA's body runs) |
| 7042 | errors |
| 7043 | event alarm handles cleared with a drop |

## 4. Forced repro (2026-12-21)

Repro `ceventstale-force`, queue `tools/harness/queues/force-pr933-1221.json` (job `force-ceventstale`). Agent step
`ceventstale_force` arms both event alarms of a household Sim's career as `RollForEvent` does, runs EA's `LeaveJob` (quit),
then runs `RunEventDelegate` as the alarm would. Off: the left career's sure-shot alarm stays armed (`verdict: BROKEN`,
`ceventstale_would` 7041). On: both alarms are dropped (`verdict: FIXED`, `ceventstale_fixed` 7040). `CEventStaleCheck
result` logs `ceventstale result (switch on|off): would 7041=n, fixed 7040=n, errors 7042=n, ...`. The NullReferenceException
branch (school left during class) is not forced. Built from code, not yet run in game.

## 5. Siblings

- Rule `careerloc-behind-isatwork-only` (`tools/static/career-event-siblings.semgrep.yml`): `CareerLoc` read behind an
  `IsAtWork` test with no null test. Over Sims3GameplaySystems, Sims3GameplayObjects, Sims3StoreObjects, UI and `mods/`
  (9,889 files): **1 hit, this one.**
- Alarm-handle scan (every `AlarmHandle` field of the career, active-career, academic and opportunity classes that is
  assigned from an `AddAlarm*` call and never passed to `RemoveAlarm` in its file): 4 hits, all locals or one-shot
  handles (`Astronomer.mTravelToSimulonVCoolDownAlarm`, a `Daycare` and a `GhostHunter` local, an `Occupation` loop
  variable); no second alarm that outlives its job.
