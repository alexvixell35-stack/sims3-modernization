# 2661: an alien NPC gets one UFO, and a grown witch child's hidden broom is destroyed (`alienufoonce`)

2026-12-22. Built from decompiled code. NOT RUN in game. Switch `alienufoonce` (tuning `kAlienUfoOnce`), default ON because it restores EA's intended behavior. Counters 29540-29545 (29546-29549 spare). Code: `mods/ts3fixes/src/AlienUfoOnce.cs`, check `AlienUfoOnceChecks.cs`.

## Cause

UFOs:

- [verified, decompiled `AgingState.AgeTransitionCompleted`] Every age-up of a Sim that is not selectable calls `SeedNPCInventory(bIsAgeUp: true)`.
- [verified, `Sim.SeedNPCInventory`, `Sim.GrantUFOsToAliens`] Its last call, `GrantUFOsToAliens`, makes a `carUfo` for an alien and adds it to the inventory. It has no age-up test and no "already has one" test. Every neighbour has a guard: umbrellas test `!isAgeUp`, vampire fruit counts what is there, trait objects and books take `bIsAgeUp`.
- [verified, `Vehicle`] A vehicle is `INonPurgeableFromNPCInventory`, so the extras are never purged.
- [verified, `CarOwnable.CanAddToInventory`] Only a teen or older can hold a car, so the count starts at teen.

Effect [inferred from code; frequency not measured]: an alien NPC holds one more UFO after each birthday from teen on. They are saved objects, and an alien who joins the household brings them all.

Hidden brooms:

- [verified, `Sim.GrantWitchTraitBroom`, `Inventory.TryToRemove`] For a teen or older EA takes the `HiddenChildBroom` out of the inventory with `TryToRemove(obj)`, which puts the object in the scene, and never destroys it. Each witch child that grows up leaves one hidden broom object in the world.

## Fix

- `GrantUFOsToAliens` is skipped when the inventory already holds a `CarUFO` (covers the age-up and any re-seed).
- After `GrantWitchTraitBroom`, a child broom EA took out of the inventory is destroyed.
- World load: an alien NPC's inventory keeps one UFO (the reserved one first). Extra generated UFOs that are not in use are destroyed. Household Sims' inventories are never swept: a UFO there may have been kept on purpose.
- No EA tuning value changes. The hooks go in only when the switch is on at load.

## Proof status

Forced repro `alienufoonce-force`, queue `tools/harness/queues/force-alienufoonce-1222.json` (Baseline-SV-Spring, needs Seasons). Built 2026-12-22 from code, not yet run in game.

- Agent step `alienufo_force`: an NPC of teen age or above reads as an alien for the test (`mAlienDNAPercentage` raised, put back at read), EA's `GrantUFOsToAliens` runs once (the first UFO) and then again (the age-up call).
- Off: 2 UFOs, 29541 (would) +1. On: 1 UFO, 29540 (fixed) +1. Errors 29544 stay 0.
- Not forced: the broom branch (29542 / 29543) and the load sweep (29545). In normal play 29543 rises once per witch child that becomes a teen with the switch off.

## Overlap

None: no other switch touches `GrantUFOsToAliens` or `GrantWitchTraitBroom`. #1243 (`travelcarnew`), docs/544 and docs/2527 are other paths. NRaas, simler90: not found patching these methods.
