# 12300. One error in a repeating alarm no longer ends it (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/AlarmSurvive.cs`, checks in `AlarmSurviveChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Where it stands in the code.** Only two places pass `bRemoveFromTimerQueue: true` to `AlarmManager.InternalRemoveAlarm`: the catch in `Simulate` and `AlarmOneShot.HandleException` (callbacks that yield). So such a call is exactly "a repeating alarm has failed". `Simulate` puts the timer back with its next time before it runs the callback. To leave the removal out is enough to keep the alarm.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `alarmsurvive` | on | 110000 / 110001 / 110002 | a repeating alarm goes on after an error; it is dropped after three errors in a row (our number) |
| `agingsteps` | on | 110003 / 110004 / 110005 | in the daily aging pass an error with one Sim no longer costs the rest of the town the day |

110006-110029 are spare.

## alarmsurvive

- Cause: when the callback of a repeating alarm throws, AlarmManager takes the alarm out at once, without a message and without a second try.
- When: One error in the daily aging alarm (AgingManager.DayPassedCallback): nobody in town ages, has a birthday, graduates or dies of old age until the game is restarted. The same holds for the daily service (family tree purge, minimum funds, opportunity calls), property income, reputation, moon events and every other repeating alarm. An alarm that is stored in the save is gone for good.
- Fix: the removal is left out for the first two errors in a row and made at the third, so that a broken alarm that repeats every minute cannot run for ever. **Three is our number, not EA's.** In a row means: the runs due after the two errors are not more than one period apart, or not more than one Sim hour for fast alarms (also our number). An alarm that its own callback has removed is left to EA. `alarmkilllog` (already in the mod) sits on the same method and now writes "kept" or "removed".

## agingsteps

- Cause: the daily aging pass is one loop over all Sims. An error with one of them ends it, and everybody after him in the list is left out.
- When: A damaged Sim fails every day: the Sims after him never age, and with alarmsurvive alone the alarm would still be dropped on the third day.
- Fix: the steps of the daily pass are guarded one by one: the daily update of a Sim, the birthday test, the aging of the Sims abroad, the entry for graduation. The error is written to the log with the step and the number of the Sim, and the loop goes on. Outside the daily pass an error reaches the caller as before.

## Overlap

- `alarmkilllog` (in the mod): same method, one hook for both.
- `gradstuckbatch` (branch fix/gradstuck1222) also hooks `School.GraduateSim`, `foreignelderdeath` (branch fix/relicsnake1222) also `AgeVacationWorldSims`. The hooks stack in any order.
- simler90's core mod has its own `DayPassedCallback` and `AgeVacationWorldSims` with the same steps. The hooks run whichever body is installed and change nothing inside it. It does not change the behaviour of `AlarmManager`.

## Looked at and left alone

- The steps of the other daily service (`Autonomy.OnceADayCallback`: family tree purge, minimum funds, favourite lots, opportunity calls, memories of the dead) have no guard of their own. With `alarmsurvive` they are tried again the next day.
- Alarms that a save has lost already cannot be put back in general. The aging alarm and the daily service are armed anew at every load.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
