# 2624. Unicorn spawn and despawn callbacks clear the spawn alarm's handle (unicornalarm, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `unicornalarm` (tuning `kUnicornAlarm`), default ON because it restores
EA's intended behavior. Source `mods/ts3fixes/src/UnicornAlarm.cs`, check `Fixes.UnicornAlarmCheck run|result`.

## EA's defect

- [verified, decompiled `UnicornPool`; EA's PostWorldInitializers list] The Pets list (EP5) has
  `init="StartSpawnAlarm" shutdown="Shutdown"` for `UnicornPool`. So this is live code, not dead code (docs/587 said
  otherwise; corrected there).
- `StartSpawnAlarm` adds two repeating `AddAlarmDay` alarms (every day) and keeps their handles in `sSpawnAlarm` and
  `sDespawnAlarm`. `Shutdown` removes both by handle.
- `SpawnAlarmCallBack` sets `sSpawnAlarm = kInvalidHandle` on every run. `DespawnAlarmCallBack` also sets `sSpawnAlarm`,
  where `sDespawnAlarm` was meant (a copy-paste slip). Neither handle should be cleared, because both alarms repeat.
- After the first evening, the spawn alarm is live but its handle is gone. `Shutdown`'s `RemoveAlarm(sSpawnAlarm)` misses
  it.
- Effect in play [inferred]: the daily spawn alarm outlives `Shutdown`. Whether the next world still runs it depends on the
  world teardown. `AlarmManager`'s `LotId` setter copies an existing global queue into a new global manager, and
  `ShutdownGlobalAlarmManager` has no managed caller. If the alarm survives, two spawn alarms fire on one evening: the
  visible unicorn is hidden again and `UnicornSpawn` is pushed twice. Not proven either way.

## Fix

Swaps of the two callbacks. EA's body runs unchanged; afterwards, a handle that was set before the call and is cleared
after it is put back. `Shutdown` then removes both alarms, as written. NPC-only (the pool unicorn), and nothing is saved.

## Counters

| Slot | Meaning |
|------|---------|
| 13840 | handle put back after a callback cleared it |
| 13841 | errors |

## Proof status

Not run in game. Offline: Roslyn build. In game, `UnicornAlarmCheck run` shows both handles and their time left.

Force test:
1. In a Pets world, call `SpawnAlarmCallBack` by reflection.
2. Read `sSpawnAlarm`.
3. Call `Shutdown()` and count the "PetPoolAlarm" alarms on `PetHousehold`.

Expected result: off, the handle is invalid and one alarm is left; on, the handle is kept and none are left, with 13840
counting.

Overlap: NRaas Traveler `UnicornPoolEx` (not installed). Its code is not used.
