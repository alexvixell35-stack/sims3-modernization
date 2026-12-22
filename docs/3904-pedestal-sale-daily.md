# 3904: pedestalsaledaily, shop pedestal sale roll once a day

2026-12-22. Built from the decompiled code, not yet run in game. Switch `pedestalsaledaily` (tuning `kPedestalSaleDaily`), **default ON** (EA bug; restores the daily roll the tuning describes). Counters 37032-37039 (block `fixes-37032`).

## 1. Bug [verified, decompiled]

`ShoppingPedestal.SetupSaleAlarms` (Into the Future clothing, object and servo-bot pedestals) adds `AddAlarmRepeating(kSaleStartHour, TimeUnit.Minutes, OnSaleCallback, "ShoppingPedestal-OnSale", AlwaysPersisted)` with `kSaleStartHour = 14`. The sale roll (`kChanceOfSale = 50`, "Chance that a sale will happen today"; a sale lasts `kDurationOfSale = 2` hours) therefore runs every 14 sim minutes, all day, on every pedestal: a pedestal is on sale most of the time, and each runs about 100 roll alarms per sim day.

[inferred] The tunable's own comment says "Range: Sim Minutes. Time between which the pedestal checks to start a sale may begin". The field name (`kSaleStartHour`), the daily chance and the 2 h sale all describe one roll a day at 14:00, so the minutes unit is read as the bug (lead item 8, 12-22 perf sweep). No tuning value changes.

## 2. Fix

A swap of `SetupSaleAlarms` removes the pedestal's current roll alarm (if any) and adds `AddAlarmDay(kSaleStartHour, every day, OnSaleCallback)` with the same name and alarm type, then stores the handle in `mOnSaleAlarmHandle`. `OnStartup` calls `SetupSaleAlarms` at creation and after every load, so an old save's 14-minute alarm is replaced at the next load. `CleanupSaleAlarms` (Dispose) removes it as before. Edit Town (`HasEditInGameModeSwitch`) and the runtime switch off run EA's method.

Switching off later: EA's method keeps any valid handle, so a pedestal saved with the fix keeps its daily roll until it is re-placed.

## 3. Counters and checks

- 37032 would, 37033 daily roll alarms set (fixed), 37034 errors, 37035 old roll alarms removed, 37036-37039 spare.
- `PedestalSaleCheck run|force|result`: `force` runs `SetupSaleAlarms` on every pedestal of the world and reads the roll alarm's time left: off, every roll is at most 14 minutes away; on, every roll is at the next 14:00 (within 2 minutes).
- Forced repro `pedestalsaledaily-force`, queue `tools/harness/queues/force-pedestalsaledaily-1222.json`. Needs a save with shop pedestals (Oasis Landing, or pedestals placed on a community lot). Off: `verdict: BROKEN`. On: `verdict: FIXED`.

Unbounded worlds: one alarm per pedestal, as in EA; nothing kept by ts3fixes.
