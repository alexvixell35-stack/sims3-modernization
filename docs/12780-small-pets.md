# 12780. Two orders of small pets that end with nothing (2027-01-02)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SmallPets.cs`, check `SmallPetsChecks.cs`. No tuning file changes, nothing new in a save. Two bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `petputdown` | on | 125730-125732: put-downs without a way (off) / done at another place or at the carrier's feet (on) / errors |
| `puppypee` | on | 125740-125743: puppies and kittens sent outside with no way (off) / done indoors or sent to the litter box (on) / errors / of those, sent to the litter box |

## What happens

**A carried pet stays in the arms.** `Sim.PutDownPet.Run` looks for one place for the two near the carrier and does not ask for a way to it. When the walk fails, at the start or on the way, the order is over. Every later order that needs free hands starts with the same put-down and fails the same way. Seen twice in a long run in a cat park; one visitor carried a kitten for at least 50 minutes. For toddlers the game tries the front door, the mailbox and the lot corners as well (`ChildUtils.PutDownClass`).

**A puppy or kitten that lives up the steps.** `Stairs.IsAllowedThrough` refuses puppies and kittens. 70 of 100 puppies and 95 of 100 kittens are sent outside to pee (shipped values). In a house on a foundation, or upstairs, there is no way. `CatPee.Run` and `DogPee.Run` then play the gesture of a failed walk and end, and the same comes again until the accident.

## The fix

**`petputdown`.** The game's own method runs first and unchanged, nothing is placed or planned before it. Only when it has found no place, or its walk has failed (no way at the start, or cut short on the way), and the pet is still in the arms, these places are tried in order: the same room, near here, front door, mailbox, the four lot corners. Each needs a planned way; at most three walks. At the end the pet is set down where the carrier stands. Of eight sides the first one is taken to which the pet has a short way of its own from the carrier (so not behind a fence or in a counter); only without such a side a cramped one. The carrier turns, nobody is moved. So the gesture of the failed walk can still be seen once, before the pet is set down.

A walk that is cut short on the way leaves no exit reason in the game. It is told by where the carrier stands: not on its place of the game's jig, while the pet's half of the order still waits. An order that was cancelled, a pet's half that was called off and a meeting of the two that was refused are left alone.

A place the player clicked ("Put Down Here") stays as it is. The next order without a place may then use the other places.

**`puppypee`.** Asked once, with the way planner: is there a way to the front door or off the lot for this pet, and if not, is there one for a grown pet? Only the second case is held by steps. A door the player has locked holds both, and then the game does what it always did. A kitten takes a litter box it can reach and that is not very dirty. Otherwise it is done in the same room at once: at a place within 3.5 m without carpet, rug, pet bowl or doorway; without one, at least away from bowl and doorway; else where it is. No gesture. Carpet is told by the word "carpet" in the game's name of the floor surface. The game itself reads that name only for sand and grass, so this word is a guess, not verified.

Grown pets are not asked at all.

## Together with other fixes

- `petfloor` (docs/887) gives a put-down a better first place. That place is tried first; the places above follow when the walk to it fails.
- `petwayout` (docs/11000) tries up to three outside doors. `puppypee` is asked before it and turns the order into the indoor one, so no door is tried.
- simler90's core has the same three methods as the game.

Not covered: no Sim carries a puppy outside to pee by free will. The game has an order only for bringing one inside. A pet in the arms of a Sim on the spot of a step or at water may still be kept when none of the eight sides is level ground of the same room.

## Test

`petputdown-force`: a test Sim puts down a kitten and a small dog on open ground (must stay as before), then in a ring of twelve chairs so tight that the game finds no place with a way. With a chair where the pet would be set down, another side must be chosen. Then the order names a place inside a closed ring of 24 chairs: clicked by the player it fails as before; chosen by the game (lower priority) the pet goes down at a later place. A walk cut short is only set up, not walked: the order as the game leaves it must be told from a cancelled one, from one the pet's side called off and from one where the carrier has arrived.

`puppypee-force`: in a house where only steps lead out, a grown cat, a kitten and a puppy are told to go outside. The cat must walk out untouched by the fix. Then the kitten again beside a pet bowl, and again with a litter box in the room.

Built but not checked by a forced case: the walks to front door, mailbox and lot corners (the check only plans them), a real walk that is cut short on the way, carpet, rugs and doorways, and water or a step beside the carrier.
