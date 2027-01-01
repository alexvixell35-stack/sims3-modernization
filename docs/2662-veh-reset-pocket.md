# 2662: an owned vehicle is not left stranded and flagged after a reset, a broken get-in or an age-up (`vehresetpocket`, `vehresetpockethh`, `ageupvehkeep`)

2026-12-22. Built from decompiled code. NOT RUN in game. Switches `vehresetpocket` (tuning `kVehResetPocket`, Sims the player does not control), `vehresetpockethh` (tuning `kVehResetPocketHousehold`, household and selected Sims) and `ageupvehkeep` (tuning `kAgeUpVehKeep`), all default ON. Counters 29520-29532 (29529, 29533-29539 spare). Code: `mods/ts3fixes/src/VehResetPocket.cs`, check `VehResetPocketChecks.cs`, two calls in `VehicleLeaks.cs`.

## Cause

The stuck flag:

- [verified, decompiled `Sim.GetVehicle`, `Sim.GetOwnedAndUsableVehicle`] `GetVehicle` asks with `bAddPending: true`: the owned vehicle it picks gets `PendingUse = true`.
- [verified, `CarOwnable.Park`, `Bicycle.Park`, `Motorcycle`, `MagicBroom`, `BoatOwnable`] Only `Park` clears it. The field is saved.
- [verified, `Sim.CanUseVehicleRightNow`] A flagged vehicle is refused for every Sim, the reserving Sim included.
- [verified, `CarOwnable.HandToolAllowUserPickup`] The hand tool refuses a flagged vehicle, and any vehicle on a world lot outside build mode.

Reset:

- [verified, `SittingInVehicle.OnReset`, `SittingInBoat.OnReset`] The Sim is taken out; only a homeless NPC's generated car goes to the inventory. `CarOwnable.Release` only plays the chirp. An owned vehicle stays where it stood, flagged.

Get-in:

- [verified, `GetInVehicleRouteAction.PerformAction`] The catch destroys only `DestroyOnRelease` vehicles. A throw or Terminate after `PlaceAt` and before the seat leaves the vehicle placed, flagged and not reserved.

Effect [inferred from code; frequency not measured]: after a reset while driving, the car, bike or broom sits in the road. No household Sim can use it (they take a taxi or another vehicle) and the player cannot pick it up. EA heals it when the same Sim arrives on the home lot, the car stands elsewhere and is still the reserved vehicle (getting in reserves it): the arrive-home code then parks it. A reset that sends the Sim home does this at once. Until then, and for good once the reservation is gone, it is stuck and survives saves.

Age-up (A5):

- [verified, `AgingState.AgeTransitionCompleted`, `Sim.SetReservedVehicle`] A selectable Sim that becomes a teen gets `SetReservedVehicle(null)`, which clears with no park and no pocket. EA's own replace path pockets the old vehicle, and `TimePortal` pockets before it clears. A child that rode to a lot and aged up there leaves the bike or training broom in that lot's rack; the arrive-home handler only looks at the current reservation.

## Fix

`vehresetpocket` (not player Sims) and `vehresetpockethh` (household and selected Sims):

- After EA's `OnReset`: the reset driver's owned vehicle has its flag cleared. When it stands loose (no space, rack, post, inventory) with nobody else in it, it goes to the driver's inventory. This is EA's own line for the homeless NPC car, applied to every owned vehicle.
- The same after a get-in that ended without seating the Sim. `vehgetinleak` (docs/544) keeps handling NPC-generated and throwaway vehicles; this covers the ones it keeps by rule.
- Hourly: an owned vehicle seen flagged, with no driver and no Sim in or using it, in two passes in a row has its flag cleared and, when loose, takes EA's driverless `Park(owner lot, null)`. Two passes an hour apart can never be a get-in in progress. This heals saves. A boat whose driver or passenger jumped off it and still swims in the sea, dives or windsurfs counts as in use (`DriverInTheWaterSimId`, `PassengersInTheWater`) and is left where it waits (corrected 2026-12-22: before, the pass took the boat home from beside its swimmer after one to two hours).

`ageupvehkeep`:

- When a selectable Sim's reservation of a home-owned vehicle that it can no longer use (`CanBeUsedBy` false) is cleared while the vehicle stands idle away from home: EA's `Park(home, null)` (a rack or stand at home), else the Sim's inventory, else the first household Sim's inventory that takes it (EA's driverless car line). If nothing takes it (no rack, no child), it stays and 29532 counts it. The test does not depend on the caller; the other callers that clear a reservation do so for a vehicle the Sim can use, or one that is home, held or destroyed.
- Not done: the age-down case also wipes a preferred car a teen could still drive (cheat-only path).

No Sim is moved; only an object is placed, like EA's own car placement. No player order is touched. No EA tuning value changes. Hooks go in only when one switch is on at load.

Default ON (user rule 2026-12-22: car, taxi and vehicle logic improvements ship on); `ageupvehkeep` restores EA's intent.

## Proof status

Forced repros, queue `tools/harness/queues/force-vehresetpocket-1222.json` (Baseline-SV-Spring). Built 2026-12-22 from code, not yet run in game. Agent step `vehreset_force`.

- `vehresetpockethh-force`: simulated, one command: a household adult, a car owned by the home placed at the Sim and flagged as `GetVehicle` flags it; EA's `PutInDriver`, then EA's `SittingInVehicle.OnReset` called directly and the car read at once. The first form read the car 8 s after a full reset and found it put away with the switch off too (three runs; read in code: EA's arrive-home parking above). The new form has not run in game. Off: still flagged, loose, 29523 (would) +1. On: flag clear, in the inventory, 29528 (fixed) +1.
- `vehresetpocket-force`: the same with a resident NPC and a real car of its home. 29522 / 29521.
- `ageupvehkeep-force`: an adult household Sim reserves a child's bike standing at a community lot; EA's `SetReservedVehicle(null)`. Off: the bike stays there, 29531 +1. On: brought home, 29530 +1. Needs a child in the household or a bike rack at home, and Generations.
- Errors 29525 stay 0.
- Not forced: the get-in path and the hourly pass (`VehResetPocketCheck sweep` runs one pass by hand).

## Overlap

- docs/544 L1 / L6 (`vehgetinleak`): same hook site for the get-in; that switch exempts household vehicles by rule and never looks at the flag. The two never act on the same vehicle (this one skips NPC-generated and throwaway vehicles of NPCs).
- docs/2527 (`npccarownerlot`), #1243 (`travelcarnew`): other paths.
- NRaas, simler90: not found patching `SittingInVehicle.OnReset` or `Sim.SetReservedVehicle`. Overwatch tows stray cars nightly; with this on there are fewer.

## Repaired 2027-01-01: a fire engine on a call

EA leaves the engine flagged and empty in front of the burning house while the crew works. The hourly pass took it for a
vehicle that was left behind and parked it at its owner lot after one to two hours. Now it is left alone while a
firefighter with this engine has a job running or the way back to the station still set (`VrpOnCall`). When both are
over, the hourly pass frees it as before. Check: `VehResetPocketCheck engine`, repro `vehresetengine-force`. The job is
put on a Sim for one call; a real fire call of that length was not played.
Proven in game 2027-01-01 (run solo-1421s): the engine stayed while the way back was set and was freed when the call was over, errors 0.
