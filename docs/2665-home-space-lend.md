# 2665: a household car may use an empty home space held for a car that is not coming (`homespacelend`, `homespacelendhh`)

2026-12-22. Built from decompiled code. NOT RUN in game. Switches `homespacelend` (tuning `kHomeSpaceLend`, lots of households the player does not play) and `homespacelendhh` (tuning `kHomeSpaceLendHousehold`, the active household's lot), both default ON (user rule 2026-12-22: car, taxi and vehicle logic improvements ship on). Counters 29570-29574 (29575-29579 spare). Code: `mods/ts3fixes/src/HomeSpaceLend.cs`, check `HomeSpaceLendChecks.cs`.

## What EA does

- [verified, decompiled `ParkingSpace.ParkVehicle`, `ParkingSpace.FadeCarIn`] Parking reserves the space for the car. The reservation stays for a car whose `LotHome` is this lot, also while the car is in an inventory or parked on another lot.
- [verified, `Vehicle.TryParkCarInSpace`, `Vehicle.GetClosestUnreservedParkingSpace`] A car that comes home takes its own reserved space, else the closest space with no reservation and no car.
- [verified, `CarOwnable.Park`] With no such space the car goes to the driver's inventory.

Effect [inferred from code]: with more cars than spaces, or one car living in a pocket, a car that comes home goes to an inventory while a reserved space stands empty. A car in an inventory cannot be used by another Sim.

## Rule added

When EA's `TryParkCarInSpace` finds no space, a space may be lent if all of these hold:

- the arriving vehicle is a car owned by the lot of the space, and that lot has a household (not an NPC-generated car);
- the space is empty and reserved for another car owned by the same lot;
- that other car is in an inventory, or parked in a space on another lot;
- that other car is not in use, has no driver and is not flagged `PendingUse`;
- EA's size rules hold (large and wide spaces).

The closest such space is taken. Its reservation is released with EA's `UnReserveSpot`; EA's `ParkVehicle` then reserves it for the car that parks. The other car later takes any free space or the inventory, as EA already does.

Hook: `Vehicle.TryParkCarInSpace`, after EA's body returned false. Only real parks reach it. The hook goes in only when one switch is on at load. No Sim is moved, no player order is touched, no EA tuning value changes.

## Proof status

Forced repros, queue `tools/harness/queues/force-homespacelend-1222.json` (Baseline-SV-Spring). Built 2026-12-22 from code, not yet run in game. Agent step `homespacelend_force`.

- `homespacelendhh-force`: at the active household's home, car X goes into a member's inventory and every empty space is reserved for X; car Y stands at home; EA's `Y.TryParkCarInSpace(home, Y)`. Off: no space, 29573 (would) +1. On: Y parked in a held space, now reserved for Y, 29572 (fixed) +1.
- `homespacelend-force`: the same at a resident NPC household's home. 29571 / 29570.
- Errors 29574 stay 0.
- Save needs: a home parking space with no car, and a member of teen age or above in the world. The setup says so if not.
- Not forced: the "parked on another lot" branch and a real drive home.
- First run (2026-12-22, Sunset Valley): `homespacelend` off BROKEN (no space, would +1); on, fixed +1 and errors 0, but the read said "parked elsewhere". Cause in the repro: cars made out of the world have no `CarOwnable.LotHome`, and EA's `SetOwnerLot` only moves a `LotHome` that is already set. EA's `FadeCarIn` alarm then cleared the lent space's reservation (it keeps one only for a car whose `LotHome` is that lot) before the read. Real household cars carry their `LotHome`; the setup now sets it on both cars. `homespacelendhh` found no active-household home space with no car in that save.

## Overlap

- docs/544 (`vehparkreserve`): hooks `GetClosestUnreservedParkingSpace`, which EA's `TryParkCarInSpace` calls first. That switch clears reservations of destroyed and NPC cars and keeps household ones by rule; this one lends a kept household reservation only while its car is away, and only when no other space is free.
- docs/2663 (`carhomepark`): works with it; a pocketed car that parks at home asks the same pick.
- #1243 (`travelcarnew`), docs/2527: other paths. NRaas, simler90: not found patching `TryParkCarInSpace`.
