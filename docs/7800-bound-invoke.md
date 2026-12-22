# 7800: call our own hooked EA methods through Bind, not MethodInfo.Invoke

2026-12-22. Built from code, not run in game. No switch and no counter: three places in our own code called a method that another of our hooks swaps, in a way the game's Mono refuses.

## 1. Cause [verified, docs/312 and docs/data/swap-stack-audit.csv]

A swap copies the hook's class word into EA's method. `MethodInfo.Invoke` (and `PropertyInfo.GetValue`) checks the target object against that class and throws `TargetException` for every instance method that is swapped. A delegate has no such check, which is why `Fixes.Bind` exists (`mods/ts3fixes/src/DelegateBind.cs`).

| Call | Swapped by | What happened |
|---|---|---|
| `EmptyPick2.cs`, `PingPongTable.GetSimsOnLotWithSim` | `EpBatch3Logic.cs` (`pingpongopponent`) | caught, counter 7482, "the list is not empty": the ping-pong case of `emptypick2` never acted (known limit of import 946) |
| `CloudedTomb.cs`, `TombRoomManager.DeleteExtraneousDesiredOpacityEntries` and `FogAppropriateRooms` | `CloudedTomb.cs` itself | the born-lot replay ended at its `tomb` step: no fog for that lot, and the steps after it (TV, horse jumps, ...) did not run |
| `CloudedCatchUp.cs`, `AlarmManager.Timer.YieldRequired` | `GameSpeed78.cs` (`alarmzeroperiod`) | the alarm snapshot of a catch-up threw at its first allowed alarm, so nothing was replayed for that lot |

The cloudedborn parts matter only with the clouded switches on (off by default). [inferred] the effects are read from the code; none was seen in a log.

## 2. Fix

All of them now call through `Bind`: `Ep2OnLotFn`, `CbTombCall` (also used for `RetrieveTombRoomInfoFromTombRoomMarkers` in the same file, which an open PR swaps) and `CxYieldFn` on the property's getter. Same methods, same arguments, same order.

## 3. Check

`tools/selftest/swapinvoke` no longer needs its exception for `EmptyPick2.cs`. The Roslyn check `hook-target-check` (branch `fix/hooktargetcheck`) reports 4 findings on the base and 0 with this change.
