# 12296. Tomb lots loaded later: three calls that can only throw

State: built, offline checks pass, NOT run in game. No switch, no counter. Test lots: any tomb lot with `kCloudedBorn` and `kCloudedTombs` on.

## 1. Fault

`MethodInfo.Invoke` on a method that ts3fixes itself has swapped throws `TargetException` (docs/312). Main does this to itself in the page-in
of a "clouded" tomb lot (docs/370 §47, §70), a lot that was left out at world start and is loaded later:

| Call | Hooked by | What the throw does |
|---|---|---|
| `CloudedTomb.CbTombAfter`: `DeleteExtraneousDesiredOpacityEntries`, `FogAppropriateRooms` | `CloudedTomb.cs` itself (`CbTombMgrHook`) | leaves `CbTombAfter`; the catch in `CloudedReplay.cs` logs `step tomb threw` and skips the rest of that lot's replay: fog, keystone panels, treasure clean-up, and every later step (TV, bars, chests, vehicles, keys, treasure rolls) |
| `CloudedSpecial.SpCall`: `TreasureSpawnPoint.SetupEventListening` | `TreasureSpawn74.cs` (`tspawninvdup`) | caught in `SpCall`, one log line per spawn point. Nothing is lost: EA's `OnStartup` and `PlaceTreasure` have both already made the subscription [verified, decompiled] |

## 2. Who sees it

Nobody with the shipped settings. `tspawninvdup` is on, but `kCloudedBorn`, `kCloudedTombs` and `kCloudedTombTreasure` are off, so no lot is
left out and neither place runs. It shows only for someone who turns the tomb switches on.

## 3. Repair

Both places call through `Fixes.Bind`, which makes a delegate and passes the swapped method's check. `SetupEventListening` then runs once more, as in EA's
own `OnTravelComplete`; `tspawninvdup` keeps one subscription. The change in `CloudedTomb.cs` is the same text as in `fix/tombfogcache`, so the
two branches merge without a conflict (its comment names that branch's `tombfogcache` hook on the third method).

## 4. Check

`node tools/selftest/swapinvoke/run.ts` missed both places. It now also finds

- `GetMethod("M", ...).Invoke(target, ...)` in one expression, also with `.MakeGenericMethod(...)`,
- a helper that looks up its string parameter with `GetMethod` and invokes it, called with the name of a swapped method.

On main without this repair it reports exactly the three calls above; with it, none. Still not seen: names built at run time, and
`PropertyInfo.GetValue` (main has one such call, `CloudedCatchUp.cs` `YieldRequired`, repaired in another open branch).
