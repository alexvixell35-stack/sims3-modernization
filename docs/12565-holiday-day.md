# 12565. The holiday on its own day in old saves, one party on the holiday (2026-12-27, reworked 2026-12-31)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/HolidayDay.cs`, checks in `HolidayDayChecks.cs`. No tuning value changes.
Code claims are [verified, decompiled] (`HolidayManager`, `SeasonsManager`, `NpcSeasonalPartyManager`, `Phone`); simler90's core has the same bodies. Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `holidaymidnight` | on | 120560 / 120561 / 120562 | the date of the holiday is exactly midnight, so it no longer counts as the day before |
| `ownholidayparty` | on | 120563 / 120564 / 120565 | the neighbours give no holiday party on the day a played Sim gives one of the same kind |

## `holidaymidnight`

- `HolidayManager.CalculateDateTimeOfHoliday` works out the holiday's midnight as the season's end minus its hour. The hour is a float made from all hours since the game began, so in an old save the result lies some ticks before midnight.
- `DateAndTime.DayOfWeek` then reads the day before. Calendar, school, work, phone, gift and conversation rules ask that date (`IsHolidayToday`, `IsThisDayAHoliday`): the day before is free, the holiday itself is a work day. Message, moodlet and the neighbours' party hang on an alarm in ticks and come on the right day.
- By calculation with the game's own code this starts at about day 340 if the game keeps the tick count exact when it turns it into a float (docs/213, docs/221), and much later and less often if it rounds the count. The command `holidaymidnight_force` with `ticks` answers which of the two it is.
- Fix: after EA's method a valid date is put on the nearest midnight, unless that is past. Counted are only dates that read as another day before.
- A date already stored in a save stays until the next season or a change of the season length.

## Taken out: `shortseasonholiday`

The first version of this change moved the holiday of a season under 7 days one day earlier, because the season changes at 8:00 (`SeasonsManager.kSeasonChangeHour`). That is the code's default. The shipped tuning (`GameplayData`, instance da46c4abc19a24ff, the FNV64 of the class name) says 23.99, so that holiday already lasts the whole day. The game test had written a season that began at 8:00 by hand and could not notice.

## `ownholidayparty`

- `NpcSeasonalPartyManager` listens for the player's party only from midnight of the holiday on. The event is sent when the player phones, often the day before, so both parties are given.
- Fix: when the neighbours' party is about to be planned, a party of that season's kind with a played host that starts on the same day stops it, as EA's listener would have done. It is a line in the existing hook of `npcseasonalparty`, no second swap. In spring every party counts, as in EA's listener.

## Not covered

- An own party that has already ended that day no longer counts, unless it was phoned in that day.

## Test

Both on Baseline-BP-Spring, both need Seasons. Each command puts everything back in its own step.

- `holidaymidnight-force`: EA's own methods make one season of 14 days after another from day 340 on until a holiday comes out before midnight; the clock field is set to noon to ask "is today the holiday?". Off: the day before is the holiday, `verdict: BROKEN`. On: the day itself, `verdict: FIXED`. Control near day 20: right in both arms.
- `ownholidayparty-force`: an own party in 8 hours, then EA's method plans the neighbours' party. Off: made, `verdict: BROKEN`. On: none, `verdict: FIXED`. Control, own party tomorrow: made in both arms.

## Result (2026-12-31, run solo-2184d)

Forced run in game, Sunset Valley, simler90's core installed, both switches off and on in one game. Both pass, no errors.

| Switch | Off | On |
|---|---|---|
| `holidaymidnight`, season ends on day 353 | The date is 1 tick before midnight of Monday and reads Sunday; noon on Sunday counts as the holiday, noon on Monday does not | Put on midnight: Monday is the holiday, Sunday is not |
| `holidaymidnight`, season ends on day 33 (control) | Right | Right, nothing changed |
| `ownholidayparty`, own pool party the same day | The neighbours' party is made | It is not made |
| `ownholidayparty`, own party the next day (control) | The neighbours' party is made | It is made |

So the fault is there around day 350, as calculated for an exact tick count. The run starts at day 340, so the first possible day is not measured.
