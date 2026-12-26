# 4603: hidden-room ambience alarms follow the Seasons day length

Date: 2026-12-22. Status: built from decompiled code, self-checks pass, NOT RUN in game. Code: `mods/ts3fixes/src/HiddenRoomAmbience.cs`,
check `HiddenRoomAmbienceChecks.cs`, agent step `hiddenroomambience_force`, repro `hiddenroomambience-force`, queue
`force-hiddenroomambience-1222`. Counters 41260-41269 (docs/registry.md). Related: docs/4600-4602 (tomb and hidden-room
fixes, no shared hook).

## Switch

`hiddenroomambience`, ON by default: restores EA's intent (day loop from sunrise + `kDaySoundsDelta`, night loop from
sunset + `kNightSoundsDelta`). No tuning value changes.

## Finding [verified, decompiled HiddenRoomMarker, SeasonsManager, WeatherControl]

- `HiddenRoomMarker.InitializeSound` (from `OnBecameActiveLot` and placement) picks the loop for the current hour from
  `World.GetSunriseTime()` / `GetSunsetTime()` and adds two `AddAlarmDay` alarms at those hours plus the deltas, only while
  the handles are invalid. `RemoveAlarms` runs only from `OnBecameInactiveLot` or a sound type of None.
- `SeasonsManager.Update` calls `WeatherControl.SetSunriseAndSunsetTimeOffsets` every update with the season-weighted
  offsets, so sunrise and sunset move from day to day.
- So on a lot that stays the active lot (a household living in a Bridgeport apartment building), the loops keep the
  hours of the day the lot became active for the whole session: after a season change the night loop starts up to hours
  before or after dark.

## Fix

Post-hooks on `StartDaySound` and `StartNightSound` (the alarm callbacks; they run once a day each). After EA's body, the
other alarm is compared with today's hour (the alarm's time left plus the hour of day) and, when more than a Sim minute
off, replaced with EA's `RemoveAlarm` and `AddAlarmDay` at today's hour with the marker's own callback and EA's alarm
name and type (`NeverPersisted`, as before). Nothing else changes; no save data, no household-specific behaviour.

## Proof status

Not run in game yet. Forced repro `hiddenroomambience-force` (Baseline-BP-Spring): the night alarm of a hidden-room
marker is armed 2 h past today's sunset + delta with EA's own calls, then EA's `StartDaySound` runs. Off arm: the alarm
stays 2 h off, would counter (BROKEN). On arm: the alarm is at today's hour, fixed counter (FIXED). Errors 0.
