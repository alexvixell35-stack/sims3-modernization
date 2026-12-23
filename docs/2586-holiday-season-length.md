# 2586. Season length change re-runs the holiday setup (holidayseasonlen, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `holidayseasonlen` (tuning `kHolidaySeasonLen`), default ON because it
restores EA's intended behavior (one holiday per season). Source `mods/ts3fixes/src/HolidaySeasonLen.cs`, rule
`HolidaySeasonLenCore.cs`, offline self-check `tools/selftest/holidayseasonlen`, agent check `Fixes.HolidaySeasonLenCheck`.

## What EA does

- [verified, decompiled `SeasonsManager.ProgressManager.SetSeasonLength` / `SetSeasonEnabled`] changing the current
  season's length (Options) moves `mExpectedEndTime` to now + the remaining share of the new length and sends
  `kCurrentSeasonLengthChanged`; disabling the current season does the same with a short end.
- [verified, `HolidayManager.OnSeasonLengthChanged`] runs `SetUpHolidayManager(CurrentSeason)`: `ClearCurrentHoliday`
  (removes the holiday buff from every actor, clears the three alarms and the date) and `CalculateDateTimeOfHoliday`
  (new end minus 2 days for seasons of 7 days or more, Invalid only if that is already past), then sets the holiday and
  its alarms.
- [verified] `OnHolidayDone` only calls `ClearCurrentHoliday`; nothing records that this season's holiday already ran.
- So: (a) after the holiday, lengthening the current season schedules a second one with its TNS, buff, holiday motive,
  NPC party, trick-or-treaters and (winter) a second work bonus; (b) on the holiday itself, any length change removes
  the buff from everyone and ends the holiday at once.

## Fix

A prefix on `HolidayManager.OnSeasonLengthChanged` (method-body swap with an original stub):

- holiday started and running today (`mCurrentHoliday` set, `now >= mStartDateTimeOfHoliday`): EA's reschedule is skipped;
  the holiday, its buffs and its `OnHolidayDone` alarm stay;
- this season's holiday already ran (no holiday, no date, and EA's `mCurrentSeason`, set only when it schedules this
  season's holiday, is the current season): skipped, so no second holiday;
- exception: when an earlier length change of this season moved the pending holiday into the past before it ran, it is
  marked (by season start, in memory; forgotten when the world is left, except for a trip) and EA's reschedule runs again, as EA would;
- a pending holiday (it moves with the season end), a disabled season and the season-transition path stay EA's.

No tuning value changes; nothing teleported or faked; EA's saved fields are only left as they are. [inferred] the in-memory
mark is lost on reload; after a reload such a never-run holiday is not rescheduled by a later lengthening (rare).
The hook goes in only when the switch is on at load. Counters 13660 reschedules skipped (holiday already ran), 13661
running holidays kept, 13662 pending holidays moved into the past by a length change, 13663 errors.

## Proof status and forced repro (not run yet)

(a) After `OnHolidayDone` (or by reflection: Invalid date, null holiday, `mCurrentSeason` = current), call
`SeasonsManager.SetSeasonLength(current, length + 7)` and read `mStartDateTimeOfHoliday`. Off: a future date. On:
Invalid (counter 13660). (b) On the holiday after `OnGiveHolidayBuff`, change the length. Off: actors lose the holiday buff.
On: they keep it (counter 13661).

Case (a) is committed as repro `holidayseasonlen-force` (agent step `holidayseasonlen_force`), queue
`tools/harness/queues/force-holidayseasonlen-1221.json`. Counters: would 14550 / 14551 (switch off at run time), fixed
13660 / 13661, errors 13663; `HolidaySeasonLenCheck("result")` logs them in one line. Case (b) is not forced. Built from
code, not yet run in game.

## Overlap

`holidaydaycount` (#1224) touches only `HowManyDaysUntilAHoliday`; `trickortreatalarm` and `npcseasonalparty` touch the
alarms the holiday starts, not this listener. simler90's core mod: `OnSeasonLengthChanged` and `SetUpHolidayManager` are the
same as EA's.
