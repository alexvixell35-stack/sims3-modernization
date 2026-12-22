# 3022: venuetotalonce, venue type and tuning read once for the hourly town population curve

2026-12-22. Built from the decompiled code, not yet run in game. Switch `venuetotalonce` (tuning `kVenueTotalOnce`), **default ON** (exact: the same curve as EA). Counters 31780-31789.

## Cost

`MetaAutonomyManager.CalculateTotalDesiredNumSims` runs on the hourly alarm (`Autonomy`), on Edit Town changes and from `Sim.cs`. It builds the town's desired-population curve: for each of 24 hours, for each public meta object, `GetMetaAutonomyVenueType()`, `GetTuning(type)` and `tuning.DesiredNumSims(venue, hour, false)`. Earlier docs measured this alarm at 1.6-1.7 ms. Venue type and tuning do not depend on the hour: the type getters read the object's own fields, `GetTuning` reads the startup tuning table and the current world, and nothing in the loop writes either.

## Fix (exact)

A swap of the method with EA's body, except that the (venue, tuning) pairs are collected once (venues with no tuning skipped, as EA skips them every hour) and the 24-hour loop runs over them. The `DesiredNumSims` calls are the same, in the same order (hour outside, venue inside), summed the same way; the day / night events at the top and `sVenueToPlayerSimAtVenueMap` set before and cleared after the loop are EA's. An exception is counted and rethrown, as EA's own loop would throw it.

Gameplay change: none (same curve); 23 fewer type and tuning reads per venue per hour.

## Composition

- `venuememo` (docs/97 H4, docs/122 §14.24) memoizes `GetTuning`; the hook still calls `GetTuning` through EA's entry, once per venue instead of 24 times, so both compose.
- `lotprune` swaps `PruneLotsThatAreNotPlayerPreferred`, another method.
- The MetaAutonomyTuning leads B3 / C3 / C4 (another branch) change what `DesiredNumSims` does inside; this hook only calls it.

## Counters and checks

- 31780 would (calls given to EA's method, runtime switch off), 31781 fixed (curves built by the hook), 31782 errors, 31783 check mismatches, 31784-31789 spare.
- `VenueTotalOnceCheck run|result`: rebuilds the curve with EA's method and with the hook's body back to back and compares the 24 hourly totals; refused inside the sunrise and sunset hours (EA's method would send its event again).
- Forced repro `venuetotalonce-force` (queue `tools/harness/queues/force-venuetotalonce-1222.json`). Off: EA's loop (would). On: the hook (fixed), check SAME.
