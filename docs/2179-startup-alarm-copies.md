# 2179. Startup alarms added again at every load (startupalarmdup, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `startupalarmdup` (tuning `kStartupAlarmDup`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/StartupAlarmDup.cs`, check
`Fixes.StartupAlarmDupCheck run|result` (`StartupAlarmDupChecks.cs`).

**With this switch on, a stadium and a solar panel keep one set of daily alarms.** In the unpatched game every save and
load adds one more copy of each, and the copies are saved. After 200 loads one stadium owns about 1,400 daily alarms. The
callbacks give the same result when run twice, so scores and concerts are not wrong; the cost is save size, load time,
alarm work every Sim day, and the solar panel's power-on sound started once per copy at sunrise.

## What EA does

- [verified, decompiled `Stadium`] `OnStartupRabbitHole` calls `AddAlarmDay` seven times (`RollForConcert`,
  `PrepareForConcert`, `UpdateSandwichBoardsForShow`, `UpdateSandwichBoardsForGame`, `StartSearchLights`, `ResetScore`,
  `StopScore`) with `AlarmType.DeleteOnReset`. No handle is kept and nothing removes them.
- [verified, decompiled `SolarPanel`] `OnStartup` calls `AddAlarmDay` for `TurnOn` (sunrise) and `TurnOff` (sunset) with
  `AlarmType.AlwaysPersisted`, again with no handle.
- [verified, decompiled `AlarmManager`] `Timer.Persisted` is `MyAlarmType < NeverPersisted`, so both types are written by
  `Write`. `Read` adds every saved timer with a callback back and rebuilds the owner index.
- [verified] Both startup methods run again at every load (`RabbitHole.OnStartup` is sealed and calls
  `OnStartupRabbitHole`).
- [inferred] The lot's alarm manager is read with the lot, before its objects start up, so the saved set is there when
  startup adds the new one. The fix does not depend on the order: it only removes a copy when two exist.
- EA's intent is one set: its other startup alarms test a stored handle first (`SpringDanceFloor`, `MagicGnome`), and
  `AlarmManager.Read` still carries EA's own purge of this same mistake for `LightGameObject` (`PurgeClassTimers`).

## Fix

Swaps of `Stadium.OnStartupRabbitHole` and `SolarPanel.OnStartup` (method-body swaps with an original stub). After EA's
body:

1. The owner's alarm handles are read from the world alarm manager and from the lot's manager (`GameObject.AddAlarmDay`
   picks one by `mLotCurrent`).
2. Only alarms whose callback target is the owner itself and whose callback method is one of the names that startup adds
   are looked at.
3. Per callback the newest stays (the one startup just made); older copies go with EA's own `AlarmManager.RemoveAlarm`.

- With the runtime switch off the hook only counts the copies (`would`) and leaves them.
- The swaps go in only when the switch is on at load.
- An old save that already holds many copies is cleaned at its next load: all but one copy per callback go.
- AlarmManager's two maps are private; the fix reads them by reflection and changes them only through `RemoveAlarm`.
  An object on a lot has its alarms in the lot's manager only. The game's `Dictionary` throws `KeyNotFoundException` for an
  absent key, also through `IDictionary`, so both reads ask `Contains` first. Before 2026-12-22 they did not: the world
  manager is read first, the read threw, and nothing was removed for such an object (seen as errors 29372 = 1 at the load
  of a play session).
- Save data: nothing new is saved, the save format is untouched. Fewer timers are written.
- Cost: once per stadium / solar panel per load, over that object's own handles.
- Unbounded worlds: per-object work at that object's startup; nothing tied to world size.

## Counters

| Slot | Meaning |
|------|---------|
| 29370 | older alarm copies removed |
| 29371 | would: copies seen with the switch off (left, as vanilla) |
| 29372 | errors; the text of each kind goes to the log once |

## Siblings looked at

The lead scan (2026-12-22) lists 55 saved-type alarms added on a startup path. 39 have a handle test or remove the old
alarm first; `MarineLifeSurfaceSpawner` is guarded by saved data; `MultiGameObjectBase` adds a 0-minute one-shot. Other
rabbit holes add their daily alarms in `OnCreation` (`Theatre`, `StellarObservatory`, `EquestrianCenter`) or use
`NeverPersisted` in startup (`SchoolRabbitHole`, `CityHall`). Only the stadium and the solar panel add a saved repeating
alarm with no handle. Each extra `PrepareForConcert` / `StopScore` copy also adds saved one-shots; with one copy left
those stop multiplying and the old ones run out on their own.

## Overlap

NRaas Overwatch has a timer cleanup that touches the same symptom. This code was written from the decompiled game only;
no NRaas code or idea was used. With both installed the second one to run finds nothing to remove.

## Proof status

Forced repro `startupalarmdup-force`, queue `tools/harness/queues/force-startupalarmdup-1222.json`. The agent step
`startupalarmdup_force` creates a solar panel out of the world (it holds one TurnOn and one TurnOff alarm, as a saved panel
does) and runs EA's `SolarPanel.OnStartup` on it again, the call a load makes. Off must show 2 + 2 alarms and `would`
29371 up by 2; on must show 1 + 1 and `removed` 29370 up by 2; errors 29372 at 0. The step counts the alarms with its own
read of the alarm manager, not with the fix's code. A real save and reload is not part of the repro: it adds two full
loads per arm and would leave extra alarms in the test save. The stadium runs through the same code but is not forced
(a second startup in one session also adds its career locations twice, which a load does not).
Built from code, not yet run in game.
