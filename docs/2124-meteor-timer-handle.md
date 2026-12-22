# 2124. Dystopia meteor showers: the roll alarm is saved, its handle is not (meteortimer, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `meteortimer` (tuning `kMeteorTimer`), default ON because it restores
EA's intended behavior. Source `mods/ts3fixes/src/MeteorTimer.cs`, check `Fixes.MeteorTimerCheck run|result`.

## EA's defect

- [verified, decompiled `MeteorShower`] `StartRandomMeteorShowerTimer` adds a repeating `AlwaysPersisted` alarm on the
  global alarm manager, so it is saved with the future world. Its handle `RandomMeteorShowerAlarmHandler` and the flag
  `mIsActivelyFalling` are plain statics: not saved, and not cleared at world quit.
- Every stop path is "if the handle is valid, remove the alarm". After a game restart the handle is invalid while the
  saved alarm lives:
  - `DisposeRandomMeteorShowerTimer` (`CauseEffectService`, the world left dystopia) removes nothing: showers go on in a
    normal or utopia future.
  - `TemporaryDisableMeteorShower` (Stellar Observatory defense grid, an opportunity reward) removes nothing, then arms
    a one-shot that calls `StartRandomMeteorShowerTimer`: a second repeating roll. Each use after a restart adds one.
  - `StellarObservatory.RecalibrateDefenseGrid`'s test reads `mIsActivelyFalling` (false after a restart), so the
    interaction is greyed out while meteors fall.
- [verified] A handle left from another save in the same session makes `InitRandomMeteorShowerTimer` a no-op.

## Fix

No hook on EA's methods. Two world events, subscribed only when the switch is on at load:

- World load finished: the global alarms whose callback is `RandomMeteorShowerCallback` (roll) or
  `StartRandomMeteorShowerTimer` (pause one-shot) are listed. One is kept: the pause if there is one, else a roll;
  none outside a dystopia. Extras are removed with EA's `RemoveAlarm`, the handle is set to the kept alarm and the flag
  to "a roll is kept". A dystopia with no alarm gets EA's `InitRandomMeteorShowerTimer`.
- World quit: both statics go back to EA's initial values.

Nothing is saved and the save format is untouched. On a 4x or streamed world the cost is one pass over the global alarm
list per world load.

## Counters

| Slot | Meaning |
|------|---------|
| 28800 | would: switch off, statics out of step at load, or still set at quit |
| 28801 | statics put in step at load |
| 28802 | extra alarms removed |
| 28803 | statics reset at quit |
| 28804 | errors |

The slots were picked by hand above every reservation: `tools/registry.ts` has no free contributor block left, so they
are not in `registry-reservations.json` and may need renumbering at import.

## Proof status

Not run in game. Offline: Roslyn build, refs-resolve-check, fix-repro-check, queue dry-run.

Forced repro `meteortimer-force`, queue `tools/harness/queues/force-meteortimer-1222.json` (home world; refused in the
future world). `MeteorTimerCheck setup` runs EA's start and clears the handle and flag as a restart does; `trigger` runs
the load step, then EA's `TemporaryDisableMeteorShower`; `read` counts the alarms. Off: the roll is still there next to
the pause (BROKEN, would 28800). On: only the pause is left (FIXED, fixed 28801). Errors stay 0.

Overlap: none built. `docs/data/external-bug-leads-1115` row 9 names the callback as an unconfirmed lead.
