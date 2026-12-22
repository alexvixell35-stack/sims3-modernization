# 2660: a dead Sim's car is kept, and an NPC's car is never sold to the player (`deathcarkeep`, `npccarsale`)

2026-12-22. Built from decompiled code. NOT RUN in game. Switches `deathcarkeep` (tuning `kDeathCarKeep`) and `npccarsale` (tuning `kNpcCarSale`), both default ON because they restore EA's intended behavior. Counters 29500-29505 (29506-29509 spare). Code: `mods/ts3fixes/src/DeathCarKeep.cs`, check `DeathCarKeepChecks.cs`.

## Cause

- [verified, decompiled `Sim.Dispose`] A Sim being disposed hands its reserved vehicle to `OnReservingSimDisposed`.
- [verified, `CarOwnable.OnReservingSimDisposed`, `BoatOwnable.OnReservingSimDisposed`] First test: the Sim is not selectable and has no home lot. Then the vehicle is destroyed. This branch is for a homeless NPC's generated car. Otherwise the car parks (the boat moors) at the Sim's home; with no free space a selectable Sim gets the "sold" notice and `SellBase` runs.
- [verified, `GameObject.SellBase`] `SellBase` always pays the active household.

A1, household death:

- [verified, `GrimReaperSituation`] For a Sim of the active household the reaper calls `MoveInventoryItemsToAFamilyMember` (the oldest living member gets the inventory, a car in it included) and then `household.RemoveSim`. Only the last Sim of a household is not removed.
- [verified, `SimDescription.LotHome`, `Sim.IsSelectable`] After the removal the dead Sim has no household: no home lot, not selectable.
- A Sim that drove somewhere keeps the car as reserved vehicle until it is home again; on a lot with no free space the car is in its inventory.
- So at `Dispose` the homeless-NPC branch fires on a household car: the car the heir just received, or the car left in a community space, is destroyed. No notice, no money. EA's own notice needs a selectable Sim, which a removed Sim can never be, so the path EA wrote for this case never runs for a household death.
- Bikes: `Bicycle.OnReservingSimDisposed` has no such first branch and does nothing with no home, so a bike survives.

A2, NPC with a home:

- [verified] A resident NPC is not selectable but has a home, so EA parks at its home, and with no free space calls `SellBase`: the player's household is paid the value of somebody else's vehicle, with no notice. NPC cars are made per career level and include the expensive models.
- [inferred] Whether a world unload (travel) runs `Sim.Dispose` for every Sim with an active Sim still set cannot be read from the managed code (the caller is native). With the fix on it does not matter: no such sale pays the active household.

## Fix

One wrapper around `OnReservingSimDisposed` on `CarOwnable`, `BoatOwnable` and `Bicycle` (a `Motorcycle` is a `Bicycle`).

`deathcarkeep`:

- A vehicle that is in another living Sim's inventory is left alone: the heir has it.
- A real owned vehicle (not `GeneratedOwnableForNpc`) of a Sim with no home, whose owner lot still has a household, takes EA's own park-or-sell path with that lot as home: park there (cars in a space, boats at a post, bikes in a rack); with no free space, EA's notice and `SellBase` when that household is the active one.

`npccarsale`:

- For a Sim outside the active household whose home has no free space: a generated vehicle is destroyed with no payment (EA's own destroy); a real one pays the household of its owner lot. The active household is paid only for a vehicle it owns (EA's code runs unchanged then).

Never touched: selectable Sims, homeless NPCs' generated cars (EA destroys them, as designed), a world with no active Sim. No EA tuning value changes. The hooks go in only when one of the switches is on at load.

Gameplay change, stated plainly: the player no longer loses the car when a family member dies away from home, and no longer gets free money when a neighbour dies or is removed.

## Proof status

Forced repros `deathcarkeep-force` and `npccarsale-force`, queue `tools/harness/queues/force-deathcarkeep-1222.json` (Baseline-SV-Spring). Built 2026-12-22 from code, not yet run in game.

- `deathcar_force` case `death`: a car owned by the active home in a household Sim's inventory, and EA's `OnReservingSimDisposed` called with a Sim that has no home and is not selectable (the state after the reaper's `RemoveSim`). Off: EA destroys the car, 29502 (would) +1. On: the car stays with the Sim holding it, 29500 (fixed) +1.
- case `sale`: a resident NPC, its home's free spaces filled through EA's `ParkVehicle`, its generated car, the same call. Off: the active household's funds rise by the car's value, 29504 (would) +1. On: funds unchanged, 29503 (fixed) +1.
- Errors 29505 stay 0. The handler takes a funds change back and removes what it made.
- Not forced: the park-at-owner-lot branch (29501).

## Overlap

- docs/544 (`vehparkreserve`, `vehgetinleak`, `vehseatdestroy`) and docs/2527 (`npccarownerlot`) do not touch this method. `farsimt4` clears the reservation before its own `Sim.Destroy`, so this wrapper never sees its demotes.
- #1243 (`travelcarnew`) hooks the travel import, not this path.
- NRaas, simler90: not found patching `OnReservingSimDisposed`.
