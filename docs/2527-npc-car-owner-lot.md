# 2527: NPC cars parked on community lots are reused, not abandoned (`npccarownerlot`)

2026-12-21. Built from decompiled code. NOT RUN in game. Switch `npccarownerlot` (tuning `kNpcCarOwnerLot`), default ON because it restores EA's intended behavior. Counters 13340-13344 (13345-13349 spare). Code: `mods/ts3fixes/src/NpcCarOwnerLot.cs`, check `NpcCarOwnerLotChecks.cs`. This corrects docs/544 §3 ("Not a leak") and answers its §6 open check.

## Cause

- [verified, decompiled `Sim.GetNpcVehicle`] An NPC with no usable vehicle gets a new car made out of the world (`GeneratedOwnableForNpc`); only `LotHome` is set. The owner lot stays null.
- [verified, `GameObject.UpdateOwnerLot`] On every lot change, an object with a null owner lot takes the lot it is on as owner lot (unless it is the street, `LotId` max). A new car that first sits on a community lot (the lot it is placed on at the route start, or the lot where `CarOwnable.Park` puts it in a space) is owned by that lot.
- [verified, `Sim.CanUseVehicleRightNow`] With `testOwnerLot: true` a vehicle whose owner lot is not the Sim's `LotHome` is refused. `GetOwnedAndUsableVehicle` uses that test in the reserved branch and in the parked search (`GetMostExpensiveUsableParkedVehicle`).
- So the NPC leaving that lot cannot use its own parked car, and `GetVehicle` calls `GetNpcVehicle` again: a second car.
- [verified, `Sim.SetReservedVehicle`] Entering the second car moves the reservation to it. The first car is not pulled into the inventory, because the same owner-lot test fails.
- The first car stays parented in the space with no reservation. Nothing in EA ever sees it again: the arrive-home handler and `OnReservingSimDisposed` only see the current reservation.
- [verified, `Inventory.SetLotOwner`] EA's own path for the same car, the NPC's inventory, sets the owner lot to the NPC's `LotHome`. A car taken from there parks on a community lot and comes back fine. That is EA's evident intent: an NPC's car belongs to the NPC's home.
- [verified, `Bicycle.Park`] Bikes take the same path. The France NPC `Scooter` (`GetNpcVehicleForSpecialWorld`, an ownable `AdultBicycle` not marked `GeneratedOwnableForNpc`) parks in any free rack, residential included, and is owned by that lot afterwards (docs vehicles lead 5, same root cause).

Effect [inferred from code; frequency not measured]: community parking fills with abandoned NPC cars over play time (the known "parking lots full of cars" that Overwatch tows nightly), later arrivals find no free space, and the world keeps more objects. In France, racks fill with NPC scooters, and one left on the player's vacation lot becomes that lot's property.

## Fix

- After EA's `CarOwnable.Park` (NPC-generated cars) and `Bicycle.Park`: when the driver is an NPC and the vehicle stayed in the world (a space or rack, not an inventory), set its owner lot to the driver's `LotHome`, as EA's inventory path does. The NPC then finds it again on its next trip (reserved branch or parked search).
- World load: an NPC-generated car already parked in a community space, not in use, whose owner lot is not its `LotHome`, gets its `LotHome` back when that lot still has an NPC household (not the active one). Cars whose NPC home is gone are counted (13343) and kept. Nothing is destroyed.
- Never touched: player drivers, household cars and lots, vehicles in use, vehicles in an inventory. No EA tuning value changes. The hooks go in only when the switch is on at load.

## Proof status

Forced repro `npccarownerlot-force`, queue `tools/harness/queues/force-npccarownerlot-1221.json` (Baseline-SV-Spring).
Built 2026-12-21 from code, not yet run in game. The agent step `npccarownerlot_force` makes an NPC's car as EA's
`GetNpcVehicle` does and runs EA's `Park` on a community lot with a free space. Off: the community lot owns the car,
counter 14110 (would) +1. On: the NPC's home owns it, 13340 (fixed) +1, 13344 (errors) stays 0.
`NpcCarOwnerLotCheck("result")` logs the counter line. The load repair (13342) is not forced here.
Natural check: docs/544's `vehicle_census` (`parked_community`, `spaces_community.car_not_reserved`) over a 3-sim-day soak, off vs on, and `NpcCarOwnerLotCheck run` before and after.

## Overlap

- `vehparkreserve` (docs/544 S1) clears dead reservations only; these cars hold the space by being parented in it, with no reservation. No conflict.
- NRaas Overwatch `CleanupVehicles` tows such cars; with this fix there are fewer to tow. simler90's core mod: not found patching `Park`.
