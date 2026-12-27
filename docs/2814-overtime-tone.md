# 2814. The end-of-shift alarm wipes the live work-tone bonus (overtimetone, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `overtimetone` (tuning `kOvertimeTone`), default ON because it
restores EA's intended behavior (an EA bug fix; it covers household Sims by design: `UpdatePerformance` runs only for
non-NPC Sims). Source `mods/ts3fixes/src/OvertimeTone.cs`, check `Fixes.OvertimeToneCheck run|result`, forced repro
`overtimetone-force` (queue `tools/harness/queues/force-overtimetone-1222.json`).

**Balance-visible, stated plainly:** a Sim who stays at work past the shift end (overtime, "stay late" opportunities)
keeps the performance bonus of the tone it works with (Work Hard and the career tones) and of the Ambitious trait, and a
tone change in overtime no longer gives a penalty. No tuning value changes.

## What EA's code does

- [verified, `Career.PerformanceBonusPerHour`] a running sum: `WorkHardTone`, `TakeItEasyTone`, `SleepAtWorkTone` and
  the career tones (Business, Criminal, Film, Journalism, LawEnforcement, Medical, Military, Music, Political, Science)
  add their modifier on begin and subtract it on end; `StartWorking` adds the Ambitious bonus, `FinishWorking`
  subtracts it.
- [verified, `Career.RegularWorkDayEndAlarmHandler`] fires at `FinishTime + 0.016` h and sets the sum to 0 with no
  `IsAtWork` test.
- [verified, `Career.UpdatePerformance`] while at work up to `FinishTime + OvertimeHours` it pays at least
  `OvertimePerfPerHour` and adds `PerformanceBonusPerHour`; the sum is only cleared again after the Sim has left
  (`!IsAllowedToWork()`).

In play: in overtime Work Hard keeps its stress cost but adds 0; switching tone subtracts the wiped modifier (Work Hard
to another tone runs at -5/h); `FinishWorking` subtracts Ambitious again, leaving a negative sum until the Sim leaves.

## Fix

A swap of `Career.RegularWorkDayEndAlarmHandler` (the Film, LawEnforcement, Medical and ProSports overrides call it, so
all careers are covered). EA's body runs; when it zeroed a non-zero sum and the Sim is still `IsAtWork` with
`WorkInRabbitHole` as its current interaction, the sum from before the handler is put back. The tones' own begin/end
pairs and `FinishWorking` then bring it back to 0 when the Sim leaves, the way a normal shift ends. Hook only when the
switch is on at load; flipped off at run time EA's zero stays and the case counts as "would".

## Siblings

- `School` overrides the handler without calling `Career`'s and never zeroes the sum at shift end (it is a `Career`
  subclass; its load fixup clears the sum only when not at work). No change.
- `ActiveCareer` and `SkillBasedCareer` have no tone sum.
- `UpdatePerformance`'s own clear runs only when the Sim is not allowed to work: correct.
- Lead (not fixed, docs/leads note 3): overtime that crosses midnight earns nothing (`IsTimeBetweenTimes` with an end
  past 24).

## Efficiency

The handler runs once per shift per Sim. Nothing to save. No efficiency switch.

## Counters

| slot | meaning |
|---|---|
| 30240 | would: the live sum zeroed while the Sim was at work, runtime switch off |
| 30241 | fixed: the sum kept |
| 30242 | errors |
| 30243 | spare (30244-30249 spare too) |

## Forced repro

`overtimetone-force` (agent step `overtimetone_force`, `ForceOvertimeToneHandlers.cs`): at 10:00 an NPC at work in
`WorkInRabbitHole` (if nobody is, EA's own work interaction is queued for an NPC whose shift allows work and the repro
polls until it arrives); +5 is added to the sum as a starting Work Hard tone does; EA's `RegularWorkDayEndAlarmHandler`
is called (virtual: the career's override runs and calls `Career`'s); the sum is read and put back. Off: 0 after the
alarm, would +1, verdict BROKEN. On: 5 kept, fixed +1, verdict FIXED. Errors 0. Side effects of the handler on that NPC
(skipped-day flag, commute history shift, end-of-day event clear) are EA's own end-of-day steps. Not run yet.
