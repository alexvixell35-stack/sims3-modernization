# 4813: The Private Eye case-call alarm re-arms after its alarm died (`pialarmstale`)

2026-12-22. Built from decompiled code. NOT RUN in game. Switch `pialarmstale` (tuning `kPiAlarmStale`), default ON: restores EA intent. Counters 42530-42532 (42533-42539 spare). Code: `mods/ts3fixes/src/PiAlarmStale.cs`, check `PiAlarmStaleChecks.cs`.

## Cause

- [verified, decompiled `PrivateEye`] `ScheduleOpportunityCall` adds the case-call alarm with `OwnerSim.AddAlarm`. For a Sim that is `AlarmManager.Global` with the Sim object as owner, `AlwaysPersisted`. The handle is kept in `mOpportunitiesAlarmHandle`, which is saved with the career.
- Both re-arm points, `OnStartup` and `OnSetupWorkDayAlarms` (also run from `OnOwnerBecameSelectable`), re-arm only when the handle `== kInvalidHandle`.
- [verified, `AlarmManager.OnDispose`] A destroyed Sim object loses all its alarms. Nothing resets the career's handle.
- So when the Sim object is destroyed and made again while the career stays [inferred: travel and return, out of the world and back], the stale handle blocks every re-arm and no case call comes again. Only `PlaceOpportunityCall` (the alarm itself) clears the handle.
- docs/976 checked only the quit-career reuse of this handle.

## Fix

- At both re-arm points, a set handle whose alarm `AlarmManager.Global` no longer holds is cleared first, so EA's own `ScheduleOpportunityCall` runs. A live alarm is never touched.
- No EA tuning value changes, no Sim is moved, no player order is touched. The hooks go in only when the switch is on at load.

## Proof status

Pure-check repro `pialarmstale-force`, queue `tools/harness/queues/force-pialarmstale-1222.json` (Baseline-BP-Spring). The trigger is a Sim object being destroyed and made again while the career keeps its saved handle, which the harness cannot do in one load. `Fixes.PiAlarmStaleCheck("probe")` builds a `PrivateEye` career object holding the handle of an alarm that was added to `AlarmManager.Global` and removed (as `OnDispose` does), then runs the fix's test:
- EA's test (`handle == kInvalidHandle`) says no re-arm: would counter (42530) +1, verdict `BROKEN`.
- The fixed test says re-arm: fixed counter (42531) +1, verdict `FIXED`.

Built 2026-12-22 from code; not yet run in game. In normal play, the would counter (switch off) or fixed counter (switch on) shows each real case at load or at a household switch.

## Overlap

None found in the repo (docs/562 `privateeyecase` covers other PI case paths). NRaas and simler90 code were not consulted.
