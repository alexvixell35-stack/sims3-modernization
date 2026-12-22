# 4812: The Stylist job retry skips a Stylist on a day off (`stylistretryoff`)

2026-12-22. Built from decompiled code. NOT RUN in game. Switch `stylistretryoff` (tuning `kStylistRetryOff`), default ON: restores EA intent. Counters 42520-42523 (42524-42529 spare). Code: `mods/ts3fixes/src/StylistRetryOff.cs`, check `StylistRetryOffChecks.cs`.

## Cause

- [verified, decompiled `Stylist`] `TryCreateJobForLowLevelStylistIfNecessary` is a static repeating alarm. It runs every `kTryCreateLowLevelStylistJobFrequency` hours and is started by any working Stylist's day start.
- It picks one random household Stylist that passes `IsValidTryAgainToCreateJobCandidate`: no jobs made today, no jobs, low level, work hour. Then it calls that Stylist's whole `RegularWorkDayStartAlarmHandler`.
- [verified, `Occupation`] That handler runs `UpdateDaysOff` first. On a work day with `mDaysOff > 0` (vacation) it takes one more day off the count and sets `mTookDayOff` / `mPaySimForTimeOff` again.
- On the last vacation day, `UpdateDaysOff` clears `mTookDayOff`. `IsDayOff` then turns false, EA makes jobs on the vacation day, and the day-off pay flag is lost.
- The candidate test has no `IsDayOff` check. With two household Stylists, one on a multi-day vacation, each pulse can burn one of that Sim's vacation days.
- EA's own day start skips its job logic on a day off (`ShouldAbortStartOfDayLogic` tests `!IsDayOff`), so the retry was meant to skip such a Stylist too.

## Fix

- Same pick: EA's candidate test, uniform random over the candidates, and EA's own handler on the pick. A Stylist whose `IsDayOff` is true is left out.
- For any other candidate, `UpdateDaysOff` changes nothing, so EA's handler is kept as it is.
- Applies to all Sims (the retry only sees the active household). No EA tuning value changes, no Sim is moved, no player order is touched. The hook goes in only when the switch is on at load.
- Not changed here: the shared static alarm handle that any Stylist's day end removes (docs/570 #12).

## Proof status

Pure-check repro `stylistretryoff-force`, queue `tools/harness/queues/force-stylistretryoff-1222.json` (Baseline-BP-Spring). A forced repro needs two household Stylists, one on a multi-day vacation, at a work hour on a work day when the 2-hour alarm fires. `Fixes.StylistRetryOffCheck("probe")` builds a Stylist object with `mDaysOff = 2` (`IsDayOff` true) and runs the fix's rule:
- EA's candidate test reads no day-off state, so EA picks it: would counter (42520) +1, verdict `BROKEN`.
- The fixed rule leaves it out: fixed counter (42521) +1, verdict `FIXED`.

Built 2026-12-22 from code; not yet run in game.

## Overlap

None found in the repo. NRaas and simler90 code were not consulted.
