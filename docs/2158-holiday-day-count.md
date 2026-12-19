# 2158. `holidaydaycount`: Trick or Treat flickers on Spooky Day (2026-12-19, static + decompiled, built, not run in game)

Code: `mods/ts3fixes/src/HolidayDays.cs` (hook on `HolidayManager.HowManyDaysUntilAHoliday`), rule `HolidayDaysCore.cs`,
tunable `kHolidayDayCount` (False), counters 11000-11003 (docs/registry.md), selftest `tools/selftest/holidaydays`, repro
`holidaydaycount-check`. Tags: [verified] = decompiled scripts and ilspycmd read locally (not committed), shipped tuning read
from the EP8 package; [inferred] = reasoning.

## 1. Bug [verified]

`HowManyDaysUntilAHoliday` finds today's midnight as `SimClock.Subtract(now, Hours, now.Hour)`. `DateAndTime.Hour` is
`(float)ticks * 0.00044444445f % 24` and `ConvertToTicks` truncates `hour * 2250` to whole ticks, so the "midnight" often
lands one tick after the real one. On the holiday itself, holiday start (midnight) minus that value is negative and the
method answers -1, as if no holiday were coming. The day count is then `(int)((float)diffTicks * 1.8518518E-05f)`, which can
truncate a whole number of days down by one when the JIT keeps more than float precision.

`TrickOrTreatSituation.CanTrickOrTreat` reads it (shipped tuning: `kTrickOrTreatUseHolidayCheck` True,
`kTrickOrTreatAvailableXDaysBeforeSpookyTime` 1, whose comment says 0 means "only on Spooky Time"). It gates:
- `TrickOrTreat` (the lot interaction) and `GetIntoCostume` tests: on Spooky Day both come and go by the minute;
- `Sim.GetOutfitForClothingChange`: a Sim wearing the trick-or-treat costume who walks outside or off the lot changes out of
  it in the minutes the answer is -1.

Size [verified offline, `tools/selftest/holidaydays` and a float32 / float64 replay]: on a day-120 holiday EA's formula is
wrong on about a third of the minutes of Spooky Day in float arithmetic, about 6% in double, and in double it also opens the
interactions two days early. The in-game `run` check replays EA's formula with EA's own `SimClock` / `DateAndTime` (the
game's JIT), so it shows the real share.

## 2. Change

With the switch on, the answer is `holidayDay - today` from whole day indices (`ticks / ticks per day`), -1 once the holiday
is over. EA's answer stays when there is no holiday (`Invalid`), Seasons is off, the tick rate is not positive, or the stored
holiday start is more than a sim-minute away from a midnight (EA builds it with the same float arithmetic, so a tick or two
off is expected and rounded to the nearest day). Nothing is saved; the method is a pure read, so the fix applies to every
caller (no household twin: no teleport, fake or save change).

## 3. Proof status

Built, not run in game. `holidaydaycount-check`: off `verdict: BROKEN`, on `verdict: FIXED`, `controls ok` (the rule is
right on every minute of the holiday and the two days before). Live counters: [11000] answers changed, [11001] would change
(switch off), [11002] EA kept, [11003] errors. Deciding test in play: Spooky Day with the switch off and on, open the lot pie
menu across a few minutes; off, Trick or Treat disappears in some minutes; on, it stays.

## 4. Siblings

The same `Subtract(t, Hours, t.Hour)` midnight appears in `HolidayManager.CalculateDateTimeOfHoliday` (the holiday start;
tolerated by the rule above) and `ScavengerManager` (an alarm time; a tick off is harmless). No other caller of
`HowManyDaysUntilAHoliday`.
