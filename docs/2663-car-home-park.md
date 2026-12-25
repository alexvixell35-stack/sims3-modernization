# 2663: a Sim that comes home with a household car in the inventory parks it (`carhomepark`, `carhomeparkhh`)

2026-12-22. Built from decompiled code. `carhomepark` showed both results in the game (see the forced repros), `carhomeparkhh` has not run there. Switches `carhomepark` (tuning `kCarHomePark`, Sims the player does not control) and `carhomeparkhh` (tuning `kCarHomeParkHousehold`, household and selected Sims), both default ON (user rule 2026-12-22: car, taxi and vehicle logic improvements ship on). Counters 29550-29556 (29557-29559 spare). Code: `mods/ts3fixes/src/CarHomePark.cs`, check `CarHomeParkChecks.cs`.

## What EA does

- [verified, decompiled `Sim.InternalOnSetLotCurrent`] On arriving home EA parks the reserved vehicle only when `!Inventory.Contains(v) && v.LotCurrent != home && !v.InUse`, then clears the reservation. A vehicle in the inventory stays there.
- [verified, `CarOwnable.Park`, `Bicycle.Park`] When a trip ends on a lot with no free space or rack, the vehicle goes to the driver's inventory.
- [verified, `Sim.CanUseVehicleRightNow`] A vehicle in one Sim's inventory cannot be used by any other Sim.
- [verified, `ParkingSpace.FadeCarIn`] A home space keeps its reservation for a car whose `LotHome` is that lot.

Effect [inferred from code; frequency not measured]: after a taxi, subway or group ride home with the car in the pocket, the car is missing from the driveway. Its home space stays reserved and empty. Another Sim whose preferred car it is calls a taxi.

## Rule added

`Sim.OnLotChangedEvent` is EA's own event, raised at the end of the same handler. When a Sim enters its home lot from another lot, each vehicle in its inventory is taken out and given to EA's `Park(home, sim)` (the call `OnRouteFinished` makes when the Sim drives home) if all of these hold:

- it is a car or a bike, owned by the home lot, not flagged `PendingUse`;
- it has a place now: the space reserved for it and empty, else a free unreserved space from EA's own pick; for a bike, a rack from EA's own picks.

Left alone:

- a vehicle that was already in the inventory when the Sim last left home in this session (the player, or EA, put it there at home);
- NPC-generated cars (EA keeps those in the inventory by design), brooms and boats;
- everything when no place is free (no remove and add back).

Not done: a world load. A Sim placed at home by a load (also after a trip abroad or a move) is not an arrival; its car is parked the next time it comes home. The mod cannot tell a car the player pocketed on purpose from one EA pocketed for the trip.

No Sim is moved; only an object is placed, like EA's own car placement. No player order is touched, no lock is bypassed, no EA tuning value changes. No method is swapped; the listener is added only when a switch is on at load.

## Proof status

Forced repros, queue `tools/harness/queues/force-carhomepark-1222.json` (Baseline-SV-Spring). Agent step `carhomepark_force`.

- `carhomeparkhh-force`: simulated, one command: a home-owned car put in a household adult's inventory, a free parking space at home (else a catalogue one put there for the test), then the fix's listener on EA's `OnLotChangedEvent` called with (another lot -> home). The first form needed an adult at home and a free space of the house and stopped at its set-up in three game runs; the new form has not run in game. Off: still in the inventory, 29553 (would) +1. On: parked in a home space, 29552 (fixed) +1.
- `carhomepark-force`: the same event with a resident NPC standing on its home lot. In the game: off still in the inventory, on parked in a home space (two loads). 29551 / 29550.
- Errors 29555 stay 0.
- Save needs: the home lot must have a parking space with no car and no reservation. The setup says so if not.
- Not forced: a real ride home, the bike branch, the left-alone rule (29556).

## Overlap

- docs/544 (`vehparkreserve`): the free-space test calls EA's `GetClosestUnreservedParkingSpace`, which that switch already hooks to clear dead reservations. No conflict.
- docs/2527 (`npccarownerlot`), #1243 (`travelcarnew`): other paths.
- NRaas Overwatch moves stray cars into an inventory; this does the reverse at home only. simler90: not found on this path.
