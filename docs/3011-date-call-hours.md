# 3011: Attraction date call stays in EA's calling hours (datecallhours)

2026-12-22. Built from the decompiled code, offline checks pass, NOT RUN in game. Branch `fix/datecallhours`, `mods/ts3fixes/src/DateCallHours.cs`. Counters: 31690 would, 31691 fixed, 31692 errors.

## Cause

`AttractionNPCBehaviorController.SetDateAlarm` sets the alarm for the next "come on a date" call for tomorrow:

- When tomorrow is a work day of the selectable Sim's occupation, the hour is `FinishTime + RandomUtil.GetFloat(1, 3)` (`kDateHoursToCallAfterWork`, shipped 1 to 3), with no clamp.
- On other days, the hour is `GetFloat(PhoneService.HourItsTooEarlyToCall, PhoneService.HourItsTooLateToCall)`, EA's calling window (6-24 in the shipped tuning).

`CareerLevel.FinishTime` is `(start + day length) % 24`. `AlarmManager.AddAlarmDay` adds the hour to the start of tomorrow and never wraps it. So:

- A work day ending after 21:00 can put the call past the window.
- A work day ending at 23:00 gives 24-26 h. The phone then rings between 00:00 and 02:00 on the day after tomorrow.
- A night shift ending between 00:00 and 04:59 can ring before 06:00.

## Fix

After EA's body, the hour of the alarm is read back, counted from the start of tomorrow as EA counts it. When that hour falls outside PhoneService's window (EA's values, read at run time, no tuning changed), the alarm is set again for tomorrow at the nearest end of the window. It keeps EA's own callback (`AttractionDateAlarm`), alarm name and alarm type. Calls already inside the window, with a one-minute slack for tick rounding, are left alone. The non-work-day branch is never touched.

Switch `datecallhours` is **default ON**. The fix applies EA's own calling window to the one branch that skipped it, and nothing else changes: the chance, the date lot and the reject counter stay EA's. Gameplay change: after a late work day, the date call comes at the latest allowed calling hour of the next day (24:00 in the shipped tuning) instead of in the middle of the night. The hook goes in only when the switch is on at load.

## Not built: lead B1 part 2 (prefer open venues for the date lot)

`AttractionDateAlarm` picks the date lot at random from every `LotType.Commercial` lot, with no "open" or "usable" test. Changing that is skipped for these reasons:

- The lot list is a local inside `AttractionDateAlarm`. A fix would need our own copy of the whole method: the chance roll, the same-lot test, the localized dialog text and the `AttractionDateCall`.
- "Open" has no single EA test that fits every commercial lot: parks and other community lots have no hours.
- It changes which lots get picked, and the lead marks it RISK.

## Proof

- Check: `Ts3Fixes.Fixes.DateCallHoursCheck("run")` tests the clamp rows against the live window; `("result")` writes the counters line, which also goes to ts3native.log.
- Forced repro `datecallhours-force` (agent step `datecallhours_force`, `ForceDateCallHoursHandlers.cs`), queue `tools/harness/queues/force-datecallhours-1222.json`:
  - Setup: the selected Sim's career level is made to run 15:00 + 8 h every day. This is test only, and undo restores it. The Sim joins a career first if it has none. With these hours `FinishTime` is 23, so every EA draw falls at 24-26 h.
  - Trigger: the step builds EA's controller for a relationship with an NPC. Its constructor calls `SetDateAlarm`. The controller is not attached to the relationship.
  - Off: the alarm is past the window (verdict BROKEN, would 31690). On: it is at the end of the window (verdict FIXED, fixed 31691).

## Siblings

`Daycare` weekend calls use `GetFloat(FinishTime + 1, kWeekendDaycareCallCutoffHour)`, which has a cutoff of its own, so they are not the same bug. Other EA call-hour draws (`OpportunityManager`, `Sim`) use the PhoneService window already.

## Overlap

`attractionalarm` (`RelAlarmGuard.cs`) patches `IsValidRelationship` of the same class, not `SetDateAlarm`.
