# 3505. Household opportunity calls ring up to 59 minutes late (oppcalltime, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `oppcalltime` (tuning `kOppCallTime`), default ON: EA's own helper
rule. Source `mods/ts3fixes/src/OppCallTime.cs`, check `Fixes.OppCallTimeCheck run|result`. Counters 34640-34642
(34643-34647 spare).

## What EA's code does

- [verified, decompiled `Sim.ScheduleOpportunityCall()`] draws the days (`MinDaysToOpportunity`..`Max`, vacation
  values away) and a minute of day between `HourItsTooEarlyToCall` and `HourItsTooLateToCall` (22:00) minus one, then
  calls the private overload with `SimClock.Hours24` as the current hour.
- [verified, decompiled `ScheduleOpportunityCall(int, int, float)`] alarm = `(numDays * 24 - currentHour) * 60 +
  minuteOfDay` minutes. `Hours24` is a whole hour, so the minutes past it are dropped: the call rings that many minutes
  (0-59) after the drawn time, and a draw near 21:59 rings after 22:00.
- [verified, decompiled `OpportunityManager.GetMinutesFromNowToPlaceOpportunityCall`] EA's own helper, used by
  PrivateEye and CelebrityManager, subtracts `HoursPassedOfDay * 60` (exact) and adds a day below 30 minutes.

## Fix

A swap of the private overload (only when on at load). When `currentHour` is the current hour (the public overload's
call), it computes the delay with the helper's rule from the same draw and hands EA's body `(0, 0, delay)`, which sets
exactly that alarm. The debug call `(0, 0, 60)` and any other call run EA's body unchanged. No tuning changes.

## Counters

| slot | meaning |
|---|---|
| 34640 | would: a call scheduled off the drawn time (runtime switch off) |
| 34641 | scheduled on time |
| 34642 | errors |

## Forced repro

`oppcalltime-force`, queue `tools/harness/queues/force-oppcalltime-1222.json`, agent step `oppcalltime_force`. Setup
moves the clock 30 minutes on when it is less than 20 minutes past the hour; trigger calls EA's private overload with
`(1, Hours24, HourItsTooLateToCall * 60 - 1)`; read compares the alarm's minutes left (`AlarmManager.Global`) with the
minutes to the drawn time. Undo draws a new call with EA's public method.

- off arm: `verdict: BROKEN` (late >= 19 minutes, would 34640 up).
- on arm: `verdict: FIXED` (on time, fixed 34641 up). errors 34642 stay 0.

## Overlap

No other ts3fixes switch, simler90 or NRaas patch on this method.
