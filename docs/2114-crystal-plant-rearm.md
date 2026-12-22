# 2114. Crystal plant: the charge wears off again after a reset (`crystalrearm`)

2026-12-22. Built from the decompiled 1.67 code, **not yet run in game**. Switch `crystalrearm` (tuning `kCrystalRearm`), default **ON**: it restores EA's own behaviour and touches no Sim.

## Cause

All claims below are `[verified]` in the decompiled `CrystalPlant` (Into the Future).

- A charged crystal plant is meant to lose charge over time: `kLostChargeEPU` (-10) every `kLostChargeTime` (8 hours), down from `kEPUFullCharge` (100) (shipped values; the code defaults are -1, 4 and 5). A full plant is neutral again after about 80 hours, and charges its flowers only while the level is 75 or more (`kEPUFlowerCharge`), about the first day. At 0 the charge type goes back to Neutral.
- The timer is one alarm, "ReduceChargeAlarm" (`AlarmType.DeleteOnReset`), started by `StartReduceChargeAlarm`. Its only caller is `ModifyEPUs`, which runs when a Sim charges the plant, at creation from a charged seed, and from the alarm's own callback while the level is above 0.
- `DoReset` runs the base reset (which deletes `DeleteOnReset` alarms) and then `Cleanup`, which removes the alarm and sets the handle invalid. The charge level and the charge type are kept. Nothing starts the alarm again: `OnStartup` only adds the two interactions, and there is no load fixup.
- The alarm is persisted (`DeleteOnReset` sorts below `NeverPersisted`), so a healthy plant keeps it over save and load. A plant saved after a reset stays without it.

In game: any reset of a charged crystal plant (the Sim using it is reset, a debug or mod reset, stuck recovery) freezes its charge. The plant keeps its charge type for good, keeps charging its crystal flowers if its level was 75 or more (`ShouldChargeFlower`), and never drops by 10 every 8 hours as tuned. Only a Sim neutralizing it by hand ends that.

## Fix

- After EA's `DoReset`, a plant that is still charged (type not Neutral, level above 0), not destroyed, and has an invalid alarm handle gets EA's own `StartReduceChargeAlarm(kLostChargeTime)`: the same call `ModifyEPUs` makes. No value is changed; the 8 hours start over at the reset.
- At every world load one pass over the world's crystal plants does the same for a plant that was saved without its alarm.
- `Dispose` is not hooked, so a plant being destroyed is left alone.
- The `DoReset` hook is installed only when the switch is on at load. With the hook in and the switch turned off at runtime, the case is only counted.

Household: no Sim is touched; the change is an object alarm EA itself would have running. On a 4x or streamed world the load pass is one `GetObjects<CrystalPlant>` per world load; the hook costs nothing until a crystal plant is reset.

## Counters

| slot | meaning |
|---|---|
| 27408 | would: a charged plant left without its alarm, switch off (after a reset, or seen at load) |
| 27409 | alarm started again after a reset |
| 27410 | alarm started again at world load |
| 27411 | errors |

`reflect_call Ts3Fixes.Fixes.CrystalRearmCheck ["run"]` gives the pure rows and a live census (plants, charged, charged with no alarm); `["result"]` writes the counter line to ts3native.log.

## Forced repro

Repro `crystalrearm-force`, queue `tools/harness/queues/force-crystalrearm-1222.json`, agent step `crystalrearm_force`:

1. `setup` builds a crystal plant the way EA's `CrystalPlantSpawner` does (GardenSoil, a "Crystal Flower" seed, `Plant.CreatePlantFromSeed`) next to a household Sim.
2. `trigger` calls EA's `SetToFullCharge(Love)` (the alarm is armed), then EA's `SetObjectToReset` (a synchronous `DoReset`), and reads the handle and the counters around that call.
3. `read`: off arm `verdict: BROKEN` (still charged, handle invalid, would 27408 up); on arm `verdict: FIXED` (handle valid again, 27409 up); errors 0.
4. `undo` destroys the plant.

No 8-hour wait is needed: a charged plant with an invalid handle is the bug state, since only the alarm's callback lowers the level.

## Overlap

None in this repo or its open PRs. `chipfamilycrystal` works on crystals in another path. simler90's core mod does not patch `CrystalPlant`.
