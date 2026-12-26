# 7700. Food and ice cream trucks (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TruckFixes.cs`, checks in `TruckFixesChecks.cs`. A swap is installed,
with an original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless
marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `foodtruckdrive` | `kFoodTruckDrive` | on | 66000 / 66001 / 66002 |
| `foodtruckbusy` | `kFoodTruckBusy` | on | 66003 / 66004 / 66005 |
| `foodtruckplate` | `kFoodTruckPlate` | on | 66006 / 66007 / 66008 |

66009-66019 are spare.

## foodtruckdrive

`TrafficManager` calls `FoodTruckManager.Update` every 0.1-0.5 h (`kTrafficCheckTime`, EA's XML). `FoodTruckBase.MoveToNewLot` answers yes
whenever the truck is on the world lot, so also while it drives. `RouteTruckToLot` then destroys the task that runs the drive and starts a
new one for another lot. The new task returns at once while `RoutingComponent.IsRouting` is true.

What the player sees depends on whether the destroyed task still clears its route list. If it does not, the truck stands in the road for
good: nobody can order (`OrderFood.Test` needs `!IsRouting`) and it still counts toward EA's maximum. If it does, the truck turns round
again and again. Which of the two happens is not traced [inferred].

EA's later `IceCreamTruck.MoveToNewLot` tests `IsRouting` first. The food truck now does the same:

| Truck | EA | Now |
|---|---|---|
| drives and moves | sent to another lot | drives on |
| drives, surplus, service should end | the drive is destroyed | drives on; the next check after it has parked ends the service |
| says it drives, but its task is gone (an old save) | never freed | reset; EA's own `DoReset` clears the route and drives on to its lot |
| says it drives, but has not moved for EA's longest check interval | never freed | the same |
| stands on the road and does not drive | sent to a lot | sent to a lot |

## foodtruckbusy

`FoodTruckManager.Update` (too many trucks or too few open lots) and `IceCreamTruckManager.Update` (closing time, winter) call `EndService`
without asking whether somebody uses the truck. `MoveToNewLot` has that test (`ReferenceList.Count > 0`), so a Sim's order could be cut off.
Now service does not end while a Sim has an order in its queue. EA asks again at the next check.

## foodtruckplate

`OrderFood.EventHandlerSwipe` moves `mContainer` to the Sim's right hand during "Take Plate". Nothing ever sets that field, so the plate
stays on the counter and jumps to the hand when the carry pose starts. The field is now filled with the plate that stands on the counter.

Siblings: a scan for private fields that are read and never set also found `Proprietor.mOutfitVenueType` (docs/7703) and the store ice
cream maker's `oldPlate` / `oldBacon` (docs/7703).

## Works with

`clouded*` (CloudedBorn.cs) hooks `OneShotRouteToLot`, `icecreamdirect` the ice cream truck's; neither is touched here. simler90's core mod
changes none of the hooked methods (docs/data/mod-method-diff.csv). Tiny UI Fix changes only the food dialog.

## Repros

`foodtruckdrive-force`, `foodtruckbusy-force`, `foodtruckplate-force` (steps `<switch>_force`, ops setup, trigger, read, undo), queues
`force-<switch>-1222`. Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. The line of `foodtruckdrive` also says whether the
destroyed drive left `IsRouting` true.
