# 2163. Deflect Scandal cooldown stuck after a trip (`deflectcooldown`, `deflectcooldownhh`)

Built 2026-12-19 from static code (ilspycmd, the alarm census in `docs/data/alarm-callback-census.csv`). Built, not run in game.
Both switches default off. Same bug shape as `conventioncooldown` (docs/2155), the Late Night sibling named in its last section.

## Bug [verified, decompiled]

When "Deflect Scandal" fails, `DeflectScandal.InRabbitHole` calls `CelebrityManager.SetDeflectScandalCooldown`. That keeps the
handle of an `AlwaysPersisted` `OwnerSim.AddAlarm` in the saved field `mDeflectScandalCoolDownAlarmHandle`.
`CanDeflectScandal()` is `handle == kInvalidHandle`, and the alarm's callback `RemoveDeflectScandalCooldown` is the only code
that resets the handle.

The Sim object owns that alarm. `AlarmManager.OnDispose` drops it with the Sim object, but the `CelebrityManager` belongs to
the `SimDescription` and outlives it. `GameStates.ImportTravellingHousehold` rebuilds the household's Sims on the return from a
trip, so a trip (or any other re-creation of the Sim object) inside the cooldown leaves the handle set with no alarm behind it.
`DeflectScandal.Definition.Test` then greys "Deflect Scandal" out with the cooldown tooltip for every later scandal, for good.

## Fix

`CanDeflectScandal` runs EA's body. When EA says no, the fix looks up the handle in `AlarmManager.Global`'s timer table. If no
timer kept under it has this manager's `RemoveDeflectScandalCooldown` as its callback, the handle is reset to `kInvalidHandle`
and the answer is yes. A handle that another world's alarm counter has since reused counts as stale too; the fix writes the
field directly instead of calling EA's `RemoveDeflectScandalCooldown`, which would remove that other alarm. A cooldown whose
alarm is still pending is untouched. Anything unknown keeps EA's answer: no owner, an owner Sim that is not instantiated, or
a field that is not found. The hook runs only from the interaction test, never on the load path. Rule:
`DeflectCooldownCore.Stale`.

The remaining cooldown ends when the handle is next read, because EA keeps no start time.

The handle is saved celebrity data, and Deflect Scandal is mostly a player Sim's action. So `deflectcooldown` alone changes
only Sims outside the household, and `deflectcooldownhh` adds household Sims.

Counters (`fixes-11150`): [11150] stale cooldowns cleared, [11151] stale cooldowns left (switch off or Sim out of scope),
[11152] errors. `kCounterSlots` raised to 11200.

## Checks

- `node tools/selftest/deflectcooldown/run.ts`: 10/10, with EA keeping the handle as the mutant.
- In game, not run yet. Repro: a publicly disgraced celebrity fails Deflect Scandal (cooldown 1-2 sim days, `kCooldownRange`),
  the household travels and comes back inside the cooldown, and the Sim is disgraced again. With the switches off, the
  interaction stays greyed for good. With both on, it is offered and 11150 is +1.

## Siblings (not built)

- `CelebrityManager.ScheduleOpportunityCallIfNecessary` (called from `Sim.OnStartup`) skips a handle that is set but whose
  `PlaceOpportunityCall` alarm went with the old Sim object, so a celebrity's special opportunity calls stop after a trip until
  the next level up. Not built: the only natural check point is `Sim.OnStartup`, which also runs on load.
- `CelebrityManager.OnSimCommittedDisgracefulAction` queues the action in the saved `mDisgracefulActionQueue` and adds a
  Sim-owned `TriggerDisgrace` alarm; a lost alarm leaves the entry behind, and every later disgrace applies the oldest entry.
