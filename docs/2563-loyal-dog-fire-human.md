# 2563. Loyal dog fire rescue picks a pet instead of a human (loyaldoghuman, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `loyaldoghuman` (tuning `kLoyalDogHuman`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/LoyalDogHuman.cs`, check `Fixes.LoyalDogHumanCheck run|result`
(`LoyalDogHumanChecks.cs`).

## The bug

- [verified, decompiled `FireSource+ReactToFire`] A dog reacting to a fire first tries `TryLoyalDogSaving`. For a Loyal
  dog and an indoor fire that is not a burning Sim, EA:
  1. takes `lot.GetObjectsInRoom<Sim>(fire.RoomId)`;
  2. keeps `item != Actor && item.SimDescription.ChildOrAbove`;
  3. picks one at random, pushes `Sim.DogBark` at it;
  4. with chance `kHumanFollowChance` (shipped 1.0, so always) sets it as `Fire.PetRunAwayFromFire.SimToBeSaved`.
- [verified, decompiled `Fire+PetRunAwayFromFire`] `SimToBeSaved` gets a queued `Terrain.GoHere` away from the fire and
  the `SavedByDogFromFire` motive.
- [verified] `GetObjectsInRoom<Sim>` holds pets (they are `Sim` objects). `ChildOrAbove` passes puppies, kittens and
  adult pets.
- Effect: with a cat or a second dog in the burning room, the Loyal dog can pick the pet. It barks at the pet and leads
  it out, and the human in the room is never alerted or led away.
- EA's intent: the tunable is named `kHumanFollowChance`, and the motive is the human "saved by dog" memory.

## Fix

A swap of `ReactToFire.TryLoyalDogSaving`. With the switch on, the hook runs EA's steps with `IsHuman` added to EA's
candidate filter.

- A burning Sim as the fire object keeps EA's own path (the original body).
- With no human in the room, it returns false, as EA does for an empty list, and the dog falls through to EA's ordinary
  fire reaction.
- EA's interactions, priority and `kHumanFollowChance` (read at use, by reflection) are used unchanged.
- Player orders: the human gets the same queued `GoHere` EA gives it. It is added to the queue, not pushed in front, so
  nothing the player ordered is cancelled.
- Scope: all Sims (not a teleport, a fake or a save change; CLAUDE.md, docs/1024).
- Cost: the hook goes in only when the switch is on at load; it runs only for dogs reacting to a fire.

## Counters

| Slot | Meaning |
|------|---------|
| 13530 | rescue aimed at a human while the room also had pets |
| 13531 | no human in the room (EA would have picked a pet), dog falls through to its fire reaction |
| 13532 | errors (EA's body runs) |
| 14390 | would: switch off, pets among EA's rescue candidates (EA's body runs) |

## Proof status

Forced repro `loyaldoghuman-force`, queue `tools/harness/queues/force-loyaldoghuman-1221.json` (Baseline-SV-Spring).
The household adopts a dog and a cat. The agent step `loyaldoghuman_force` puts the Loyal dog, the cat and the human in one
indoor room and runs EA's `TryLoyalDogSaving` up to 8 times. Off: the dog barks at the cat, `loyaldoghuman_would` (14390)
counts. On: the human every time, `loyaldoghuman_fixed` (13530) counts; errors (13532) stay 0. Built from code, not yet run
in game.
