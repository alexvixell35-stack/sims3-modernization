# 2742. trafficguard: a lot with no street parking throws in food truck, ice cream truck and traffic code

2026-12-22. Code-read fix, built, offline checks pass, NOT RUN in game. Switch `trafficguard`, default ON (crash guard).
Counters 29920-29925. Forced repro `trafficguard-force`, queue `tools/harness/queues/force-trafficguard-1222.json`.

## 1. The bug [verified, decompiled]

`Lot.StreetParking` answers null for a houseboat lot whose houseboat is missing, is not docked or has no port lot (and
for the world lot). Some readers test for null (`CarNpcManager.InitCarForLotRoute`, `Lot.HasValidStreetParking`, the
`FreeParkingSpotForCar` calls of services). These do not:

| Site | Which lot | Reachable |
|---|---|---|
| `FoodTruckBase.OneShotRouteToLot` | `FindLotToEndService`: a random pick of all lots except the active and home lots | yes: any food or ice cream truck ending service in a world with an undocked houseboat |
| `IceCreamTruck.OneShotRouteToLot` | the same pick | yes, same |
| `IceCreamTruckManager.AddTruckIntoWorld` | the first lot of `LotManager.AllLots` that is not the world lot | when that lot is an undocked houseboat lot |
| `FoodTruckManager.AddTruckIntoWorld` | a lot with a wide parking space | only if such a lot is a houseboat lot |
| `CarNpcWithNoDriver+LiteDriver.Simulate` | a random commercial lot | only for a commercial houseboat lot |
| `TrafficManager+UpdateTrafficTask.Simulate` | a lot holding an `IGenerateCarTraffic` object (building shells) | not with EA's objects: no shell stands on a houseboat [inferred] |

`TrafficManager`'s task catches `ResetException` only. Any other throw in a pass ends the task; nothing restarts it, so
ambient taxis and the food truck updates stop until the next load.

So the lead's traffic-task case is the least likely one. The truck sites are the real exposure, most of all in Isla
Paradiso.

## 2. The fix

`TrafficGuard.cs`, one place for every reader.

1. A null answer of the `Lot.StreetParking` getter becomes one shared `StreetParking` with no spots (`mParkingSpots`
   null). EA's own methods then answer what they answer for a lot with no road: `GetParkingSpotForCar` false,
   `FreeParkingSpotForCar` nothing.
2. `StreetParking.ParkingIsOnSamePieceOfLand` answers false for that one object. With that, no null test changes its
   meaning:
   - `Lot.HasValidStreetParking` is false, as for null, so `LotManager.GetNearestLot(requireStreetParking)` and
     `InitCarForLotRoute` pick the same lots;
   - `CarpoolManager`'s `CheckIfSimShouldSkipCarpool` (`null || !ParkingIsOnSamePieceOfLand`) gives the same answer;
   - every other test guards a `FreeParkingSpotForCar` (now a no-op) or a `GetParkingSpotForCar` (now false).
3. A throw other than a reset inside the traffic task costs that pass only: the task sleeps EA's `kTrafficCheckTime` and
   runs EA's loop again. With the switch off the throw is counted and rethrown.

No car is moved. No tuning value is read into a decision or changed. No Sim, lock or player order is involved.

Hooks: `Lot.get_StreetParking`, `StreetParking.ParkingIsOnSamePieceOfLand`, `TrafficManager+UpdateTrafficTask.Simulate`
(new); the spot counter rides `ParkingSpotHook` (UnseenThrottle.cs).

Default ON: a crash guard with EA's own "no spot" answer, and cars and taxis are the user's top priority (2026-12-22).

## 3. Counters

| Slot | Meaning |
|---|---|
| 29920 | spot requests answered on the empty parking: an EA null call avoided (fixed) |
| 29921 | null answers of the getter with the switch off (would) |
| 29922 | errors |
| 29923 | null answers replaced by the empty parking |
| 29924 | traffic task ended by an exception, switch off |
| 29925 | traffic task passes restarted |

29926-29929 spare. 29921 and 29923 also count readers that test for null. The slots were written by hand under the
registry lock: the contributor counter range is full.

## 4. Proof

Forced repro `trafficguard-force` (agent step `trafficguard_force`): one ordinary lot's `mStreetParking` field is null
for one call of EA's own `FoodTruckManager.AddTruckIntoWorld(lot)`; the field is put back and the truck destroyed.

- Switch off: EA throws `NullReferenceException`, `would` 29921 goes up, verdict BROKEN.
- Switch on: no throw, `fixed` 29920 goes up, verdict FIXED.
- Errors 29922 must stay 0.

The task-restart part is not forced (nothing throws inside a pass on demand). Its counters show it in normal play.
Harness check: `Ts3Fixes.Fixes.TrafficGuardCheck("run" | "result")`.

## 5. Known leftovers

- When `GetParkingSpotForCar` says no, `TrafficManager` leaves the `CarTaxiLightweight` it just created out of the
  world. That is EA's path for any lot with no road spots; not changed here.
- `nocommercialcar` guards the empty-list throw in `LiteDriver` only. No overlap.

## 6. Larger worlds

One reference test per getter call and one shared object. No world-size assumption.
