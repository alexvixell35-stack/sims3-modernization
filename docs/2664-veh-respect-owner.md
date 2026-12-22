# 2664: a Sim does not take another household member's preferred car when a different one will do (`vehrespectowner`, `vehrespectownerhh`)

2026-12-22. Built from decompiled code. NOT RUN in game. Switches `vehrespectowner` (tuning `kVehRespectOwner`, Sims the player does not control) and `vehrespectownerhh` (tuning `kVehRespectOwnerHousehold`, household and selected Sims), both default ON (user rule 2026-12-22: car, taxi and vehicle logic improvements ship on). Counters 29560-29565 (29566-29569 spare). Code: `mods/ts3fixes/src/VehRespectOwner.cs`, check `VehRespectOwnerChecks.cs`.

## What EA does

- [verified, decompiled `Sim.GetOwnedAndUsableVehicle`] The order is: the vehicle of the current interaction, the firefighter truck, the reserved vehicle, the career car, the Sim's own preferred vehicle, the motorcycle or bike trait picks, then the most expensive usable vehicle from the inventory, the current lot and the home lot.
- [verified, `Sim.GetBroomOrMostExpensiveUsableVehicle`] That last pick takes brooms first, then the highest `Value` that passes `CanUseVehicleRightNow`. It never asks whether the vehicle is another member's preferred one.
- [verified, `SimDescription.GetPreferredVehicle`, `GetPreferredBoat`] "Set as preferred" stores one car, bike or broom and one boat per Sim.

Effect [inferred from code]: the teen leaves first in the parent's sports car. The parent finds it in use and takes the old car or a taxi. The preference works only for whoever leaves first.

## Rule added

In `GetBroomOrMostExpensiveUsableVehicle`:

- Vehicles of the list that another member of the Sim's household prefers are set aside. EA's own method picks from the rest.
- If it finds a usable one, that is the pick.
- If not, EA's pick over the full list stands. A claimed car is still used when it is the only usable one; the Sim never takes a taxi in its place.
- The same for boats (the boat pass uses the same method and the preferred boat).

Untouched, because EA decides them before this method: a car the player picked for the interaction, the reserved vehicle, the Sim's own preferred vehicle, career and trait picks. No EA tuning value changes. The hook goes in only when one switch is on at load.

Known limit: the pick is per list (inventory, then current lot, then home lot). A claimed car on the current lot wins over an unclaimed one that is only on the home lot when the two lots differ.

## Proof status

Forced repros, queue `tools/harness/queues/force-vehrespectowner-1222.json` (Baseline-SV-Spring). Built 2026-12-22 from code, not yet run in game. Agent step `vehrespect_force`.

- `vehrespectownerhh-force`: a household adult B holding two home-owned cars; EA's `GetOwnedAndUsableVehicle` picks one; member A's preferred vehicle is set to that one; the same call again. Off: the claimed car, 29563 (would) +1. On: the other car, 29562 (fixed) +1.
- `vehrespectowner-force`: the same in a resident NPC household. 29561 / 29560.
- Errors 29564 stay 0.
- Save needs: a household with an adult that holds no vehicle and has no reserved or preferred one, plus a second member in the world. The setup says so if not.
- Not forced: the "only usable one" branch (29565), parked cars, boats.

## Overlap

- #1291 (`broompickusable`) swaps the same method. A free broom nobody can ride now hid the free car next to it, so the claimed broom was taken; with both switches the answer depended on the order of the two hooks. Corrected 2026-12-22: the free vehicles are asked for once more without the brooms. A small model of both hooks over every list of up to five vehicles (broom or not, usable or not, claimed or not) gives the same answer in either order; before, 1,968 of 37,448 lists differed. No list ever ended in a taxi while a vehicle was usable.
- #922 (`vehpick`) and docs/544: same method family (`GetOwnedAndUsableVehicle`), other methods. This switch swaps only `GetBroomOrMostExpensiveUsableVehicle`.
- #1243 (`travelcarnew`), docs/2527: other paths.
- NRaas, simler90: not found patching this method.
