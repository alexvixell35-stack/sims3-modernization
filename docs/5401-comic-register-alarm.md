# 5401. Comic register magic-hour alarm (comicregalarm, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `comicregalarm` (tuning `kComicRegAlarm`), default ON (restores EA's
intent). Source `mods/ts3fixes/src/ComicRegAlarm.cs`, check `Fixes.ComicRegAlarmCheck run|result` (`ComicRegAlarmChecks.cs`).

## Bug

- [verified, decompiled `Sims3.Gameplay.Objects.Register.HobbyShopRegister`] `OnStartup` runs for every comic register
  (each one at a world load, a bought one at once) and does `sMagicHourAlarm = AlarmManager.Global.AddAlarmDay(
  kTimeOfMagicHour, all days, OnMagicHourAlarm, ..., NeverPersisted, no owner)`.
- [verified] The handle, the callback and the stock (`bookList`) are all static: one alarm for the whole shop stock is the
  design. Each register overwrites the handle, so with N registers N alarms run; the static `Shutdown()` removes only the
  last handle and has no caller. A register bought in buy mode adds one more; the alarms have no owner and stay after the
  last register is deleted.
- Effect: every day at 17:00 `CreateComicList` clears and rebuilds the vintage comic stock (new random issues and prices)
  N times, plus wasted work while no register exists.
- `BotShopRegister` and `PotionShopConsignmentRegister` keep the same static handles but add them once in a static
  `Startup()`: not affected (sibling sweep over every static AlarmHandle assigned in an instance `OnStartup`: this is the
  only one).

## Fix

- Swap of `HobbyShopRegister.OnStartup`: before EA's body, every live global alarm whose callback is `OnMagicHourAlarm`
  is removed, so EA's add leaves exactly one.
- Swap of `ShoppingRegister.Dispose` (stacks on `disposebase`'s hook; acts only for a comic register): when the last comic
  register in the world goes, the alarm is removed.
- Player orders: untouched. No EA tuning value changes (`kTimeOfMagicHour` stays EA's). Scope: world objects, no Sims.
  No save change (NeverPersisted alarm). Cost: one alarm table walk per comic register startup or dispose.
- Unbounded worlds: one alarm per world, nothing tied to world size.

## Counters

| Slot | Meaning |
|------|---------|
| 46010 | would: switch off, a register startup added a second magic-hour alarm |
| 46011 | fixed: old alarms removed at a startup |
| 46012 | errors |
| 46013 | alarm removed when the last comic register went |
| 46014 | alarms removed in all |

## Proof status

Forced repro `comicregalarm-force`, queue `tools/harness/queues/force-comicregalarm-1222.json`. The repro buys a comic
register; each arm runs its `OnStartup` again (what every register does at a load) and counts the global alarms whose
callback is `HobbyShopRegister.OnMagicHourAlarm`. Off: one more (`would` 46010). On: one in total (`fixed` 46011). Then the
registers on the lot are destroyed: with none left in the world the alarm must be gone (46013, GONE); with registers
elsewhere one alarm stays (KEPT). Errors 0. Needs the comic register in the buy catalogue (else N/A). Built from code, not
yet run in game.
