# 3025: venue population math, engine constants and the desire-function call (venuedesireconst, venuedesirefn)

Date 2026-12-22. Source: decompiled `MetaAutonomyTuning`, `MetaAutonomyManager` (ilspy), the Venues tuning XML. Built, NOT RUN in game.
Code: `mods/ts3fixes/src/VenueDesireCalc.cs`, check `VenueDesireCalcChecks.cs`, forced repro `venuedesirecalc-force`
(queue `tools/harness/queues/force-venuedesirecalc-1222.json`, agent step `venuedesire_force`).

## 1. What EA does [verified, decompiled]

`MetaAutonomyTuning.DesiredNumSims(venue, hours24, pref)` is the desired-Sim count of a venue. Callers: every venue
score (`Autonomy.GetDesiredNumSimsForMetaObject`), `Lot.HowMuchItWantsSimToCome`, `BakeSaleTable`, and the hourly
`MetaAutonomyManager.CalculateTotalDesiredNumSims` (24 hours x every public venue, docs measured it at 1.6-1.7 ms).

- `DesiredNumSims` calls `GetCapForSimsBasedOnDeviceConfiguration` on every call: `DeviceConfig.GetProcessorLevel`, a
  native call, mapped to 4 / 9 / 13 / 20.
- `TryGetDesireCurve` (curve venues) asks `GameUtils.IsDowntownWorld()` (native world type) and `SimClock.IsFullMoon()`
  (`World.GetLunarPhase()` when Supernatural is installed) on every call, then maps the population type to its
  `_Downtown` / `_FullMoon` curve.
- `GetSimCountForVenueWithCustomDesireFunction` (venues whose Venues XML `Time` column names a function) calls
  `DesiredSimFunction.Invoke(null, new object[] { venue, hours24 })` (an array, a boxed float, a boxed bool result, the
  reflection call), then asks the world type and the moon again and picks one of eight counts.

The Venues XML names a function for three rows only: Theatre, Stadium and EquestrianCenter, all
`Sims3.Gameplay.Objects.RabbitHoles.<X>,Sims3GameplayObjects:IsShowing`, signature `bool IsShowing(RabbitHole, float)`.

## 2. Fix

- `venuedesireconst` (tuning `kVenueDesireConst`, ON, exact): the processor cap is kept once per session (the device
  rating is read once by the engine and does not change while the game runs); the world type once per world (cleared at
  world load finish and at quit); the full-moon answer once per sim tick (`TickStamp`, which also rebuilds after 100 ms of
  wall time, so a phase set from the options panel while paused shows at once). EA's curve mapping and count pick then
  run unchanged (`VdCurveIndex`, `VdCount`). A negative population type still goes to EA's method (it throws there).
- `venuedesirefn` (tuning `kVenueDesireFn`, ON, exact): a typed delegate `bool (RabbitHole, float)` is bound once per
  `MethodInfo` (`Delegate.CreateDelegate`) and called instead of `MethodBase.Invoke`. EA's `Invoke` stays the path when
  no delegate binds (a mod's function with another signature) or the venue is not a `RabbitHole` (Invoke's own argument
  error then comes as before). An exception from the function is handed on wrapped in a `TargetInvocationException`,
  as `Invoke` does.

Hooks go in only when a switch is on at load (`ApplyTuned`); the runtime switch picks EA's path per call (the repro's
off arm). Off the sim thread every hook runs EA's method: docs/122 H5 (`AutShadow` `AutDesireHook` on
`GetSimCountForVenueWithCustomDesireFunction`) still aborts `desirefn` on the worker whichever swap is outer, because
both hooks hand the worker call to the stub.

Gameplay change: none. Same counts, same curves, same exceptions; fewer native calls and no reflection call per venue
score.

## 3. Counters (31800-31819)

| slot | meaning |
|---|---|
| 31800 | venuedesireconst would (runtime switch off: an engine read the memo would answer) |
| 31801 | venuedesireconst fixed (answers from the memo) |
| 31802 | venuedesireconst errors (the check found an answer that differs from EA's) |
| 31803 | memo fills (engine reads made by the memo) |
| 31804 | world clears |
| 31805 | check compares |
| 31810 | venuedesirefn would (runtime switch off: reflection Invoke) |
| 31811 | venuedesirefn fixed (typed delegate calls) |
| 31812 | venuedesirefn errors (bind threw something other than a signature mismatch, or the check found a difference) |
| 31813 | EA's Invoke kept (no delegate for the function, or the venue is no RabbitHole) |
| 31814 | delegates bound |
| 31815 | check compares |

31806-31809 and 31816-31819 spare.

## 4. Check and repro

`VenueDesireCalcCheck run`: the curve-index rows, then live every public venue's `DesiredNumSims` for hours 0-23 and
`TryGetDesireCurve` for all 16 types per tuning, through the hooks against EA's own method (hooks bypassed), bit for bit
(curves by reference). Verdict SAME / MISMATCH. `result` writes the counter line to ts3native.log.

Repro `venuedesirecalc-force` (Baseline-SV-Spring: a theatre and a stadium): both switches off, then on; each arm runs
EA's `CalculateTotalDesiredNumSims` 3 times. Off: verdict EAPATH (would counters up), on: MEMO (fixed counters up), the
check SAME in both arms, errors 0.

## 5. Lead not built: B3 (popular / dead-zone counts of desire-function venues)

The parsed `DesiredSimsCountWhenVenueIsDeadZone`, `...PopularForActiveHousehold` (and the Downtown / FullMoon forms) are
never read, and the XML gives them real values (dead zone 1, popular 4, against not-here 2 and here 6). Not built: the
three venues are rabbit holes, `UncappedDesiredSimsCount` applies the player's lot preference only when `venue as Lot` is
not null (never for a rabbit hole, curve venue or not), and `MetaAutonomyManager.UpdatePlayersLotPreference` returns
early when the Sim's current interaction targets a `RabbitHole`. EA keeps rabbit-hole visits out of lot popularity on
purpose, so reading those fields would add behaviour EA's code does not show.
