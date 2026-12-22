# 4901. Fruit and veg stand daily alarm (fvstandalarm, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `fvstandalarm` (tuning `kFvStandAlarm`), default ON. Source
`mods/ts3fixes/src/FvStandAlarm.cs`, check `Fixes.FvStandAlarmCheck run|result` (`FvStandAlarmChecks.cs`).

## Bug

- [verified, decompiled `Sims3.Store.Objects.FruitVeggieStand`] A stand that was never placed (`mWasPlacedInWorld`
  false, i.e. just bought) subscribes the instance handler `OnPlacedInWorldHandler` to the static
  `World.OnObjectPlacedInLotEventHandler` in `OnStartup`. On its own placement the handler sets `mWasPlacedInWorld` and adds
  `AlarmManager.Global.AddAlarmDay(kTimeOfSale, all days, OnDailyAlarm, ..., NeverPersisted, no owner)` into `mDailyAlarm`.
- [verified] The handler is never removed, and nothing removes the earlier alarm: `Shutdown()`, the only
  `RemoveAlarm(mDailyAlarm)`, has no caller. Each later move of the stand in buy mode adds one more daily alarm and
  overwrites `mDailyAlarm`.
- [verified] `Dispose`, `Destroy` and `Cleanup` remove neither the alarms nor the handler (global alarms without an owner),
  so a sold stand keeps running `OnDailyAlarm` until the next load.
- Effect: after N placements in one session, N consignment sale runs (`SellConsignedItems`) and N consign-attempt decays
  happen every day; consigned items sell faster than tuned. After a load `OnStartup` adds exactly one alarm and does not
  subscribe, so one alarm per stand is plainly EA's intent.

## Fix

A swap of `FruitVeggieStand.OnPlacedInWorldHandler`: on the stand's own placement the live daily alarm is removed before
EA's body adds the new one, so a stand holds one alarm however often it moves. A swap of `FruitVeggieStand.Dispose`
removes the daily alarm and the handler (EA's own delegate) after EA's body.

- Player orders: untouched. No EA tuning value changes (`kTimeOfSale` and the decay stay EA's).
- Scope: all households. No teleport, fake or save change (the alarm is NeverPersisted).
- Cost: the hooks go in only when the switch is on at load; one field read per placement event.
- Unbounded worlds: per-stand work; nothing tied to world size.

## Counters

| Slot | Meaning |
|------|---------|
| 43010 | would: switch off at runtime, a placement added a second daily alarm |
| 43011 | fixed: the old alarm removed before EA's add |
| 43012 | errors |
| 43013 | alarm and handler removed at Dispose |

## Proof status

Forced repro `fvstandalarm-force`, queue `tools/harness/queues/force-fvstandalarm-1222.json`. The setup buys a stand and
raises the engine's own placed-in-lot callback (`World.OnObjectPlacedInLot`) once for its first placement if it holds no
alarm yet. Each arm raises the callback for the stand again (a move in buy mode) and counts the global timers whose
callback targets the stand. Off must show one more alarm (`would` 43010), on must keep the count (`fixed` 43011), errors 0.
At the end the stand is destroyed: its handler must be gone and its alarm removed (43013). The off arm's extra alarm stays
behind as EA leaves it. Needs store content (the stand); without it the setup step fails and the job is N/A.
Built from code, not yet run in game.
