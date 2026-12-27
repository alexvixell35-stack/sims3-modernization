# 12565. A whole holiday in short seasons, one party on the holiday (2026-12-27)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/HolidayDay.cs`, checks in `HolidayDayChecks.cs`. No tuning value changes.
Code claims are [verified, decompiled] (`HolidayManager`, `SeasonsManager`, `NpcSeasonalPartyManager`, `Phone`); simler90's core has the same bodies. Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `shortseasonholiday` | on | 120560 / 120561 / 120562 | in a season shorter than 7 days the holiday is one day earlier, so it lasts the whole day |
| `ownholidayparty` | on | 120563 / 120564 / 120565 | the neighbours give no holiday party on the day a played Sim gives one of the same kind |

## `shortseasonholiday`

- `HolidayManager.CalculateDateTimeOfHoliday` puts the holiday two days before the end of a season of 7 days or more. In a shorter season it takes the end day itself.
- The season changes at 8:00 (`SeasonsManager.kSeasonChangeHour`), so that holiday lasts from midnight to 8:00. The message and the moodlet come at 5:00, the neighbours' party would be planned at 11:00.
- Fix: after EA's method, when the season is shorter than 7 days, the date moves one day earlier. It never goes before the first midnight of the season and never into the past; then EA's date stays.
- Other readers use the same field and follow it: calendar, school and work (day off), phone, trick or treat, autonomy, conversations and wishes.
- A holiday already set in a save stays until the next season.

## `ownholidayparty`

- `NpcSeasonalPartyManager` listens for the player's party only from midnight of the holiday on. The event is sent when the player phones, often the day before, so both parties are given.
- Fix: when the neighbours' party is about to be planned, a party of that season's kind with a played host that starts on the same day stops it, as EA's listener would have done. It is a line in the existing hook of `npcseasonalparty`, no second swap. In spring every party counts, as in EA's listener.

## Not covered

- Seasons of one day keep EA's date: they have no full day.
- Changing the season length between 0:00 and 8:00 on the moved holiday gives a second, short holiday.
- In a season of two days EA's message two days ahead lies in the past.
- An own party that has already ended that day no longer counts, unless it was phoned in that day.

## Test

Both on Baseline-BP-Spring, both need Seasons. Each command puts everything back in its own step.

- `shortseasonholiday-force`: a season that began today at 8:00 and lasts 4 days is written into the game's fields, then EA's method sets the date. Off: 8 hours before the change, `verdict: BROKEN`. On: 32 hours, `verdict: FIXED`. Control, seasons of 7 days and 1 day: EA's date in both arms.
- `ownholidayparty-force`: an own party in 8 hours, then EA's method plans the neighbours' party. Off: made, `verdict: BROKEN`. On: none, `verdict: FIXED`. Control, own party tomorrow: made in both arms.
