# 12780. Two orders of small pets that end with nothing (2027-01-02)

Status: built from code. First game run on 2 January 2027 (run multi-29b, Sunset Valley): only the off arms ran, both stopped at mistakes of the check, see "Game run". Repaired, NOT YET RUN again. The fix itself (switch on) has not run in game. Source `mods/ts3fixes/src/SmallPets.cs`, check `SmallPetsChecks.cs`. No tuning file changes, nothing new in a save. Two bugs of the game. Mutation run: skipped.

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

**`puppypee`.** Asked once, with the way planner: is there a way to the front door or off the lot for this pet, and if not, is there one for a grown pet? Only the second case is held by steps. A door the player has locked holds both, and then the game does what it always did. A kitten takes a litter box it can reach and that is not very dirty. Otherwise it is done in the same room at once: at a place within 3.5 m without carpet, rug, pet bowl or doorway; without one, at least away from bowl and doorway; else where it is. No gesture. Carpet is told by the game's name of the floor surface, "cpet" (`SurfaceTypes`; the floor of the test room answered it in the first game run). The first build looked for "carpet", a name the game does not have, so it would have taken every carpet for a hard floor.

Grown pets are not asked at all.

## Together with other fixes

- `petfloor` (docs/887) gives a put-down a better first place. That place is tried first; the places above follow when the walk to it fails.
- `petwayout` (docs/11000) tries up to three outside doors. `puppypee` is asked before it and turns the order into the indoor one, so no door is tried.
- simler90's core has the same three methods as the game.

Not covered: no Sim carries a puppy outside to pee by free will. The game has an order only for bringing one inside. A pet in the arms of a Sim on the spot of a step or at water may still be kept when none of the eight sides is level ground of the same room.

## Test

`petputdown-force`: a test Sim puts down a kitten and a small dog on open ground (must stay as before), then in a ring of twelve chairs so tight that the game finds no place with a way. With a chair where the pet would be set down, another side must be chosen. Then the order names a place inside a close ring of 26 or 32 chairs: clicked by the player it fails as before; chosen by the game (lower priority) the pet goes down at a later place. A walk cut short is only set up, not walked: the order as the game leaves it must be told from a cancelled one, from one the pet's side called off and from one where the carrier has arrived.

`puppypee-force`: in a house where only steps lead out, a grown cat, a kitten and a puppy are told to go outside. The cat must walk out untouched by the fix. Then the kitten again beside a pet bowl, and again with a litter box in the room. Before each order the check ends the visit the game has started for the animal (the house can belong to other people) and puts it back if it has been moved. If the game sends a puppy or kitten to another lot during the order, the off arm asks again, twice at most; in the on arm that is a failure.

## Game run

2 January 2027, run multi-29b, switch off:

- `petputdown-force`, passed: open ground, a free side beside a chair, kitten and small dog stay in the arms when shut in, later places with a way. Not passed: the closed-off place. The 24 chairs at 2.2 m left the Sim a way in (log), so the clicked place, the cut-short walk and the order with a closed-off place were not asked. Now the chairs stand closer (26 at 1.3 m, 32 at 1.6 m), at up to four places. That they close the place is not yet seen; the log says for each ring whether there is a way and how long it is.
- `puppypee-force`, passed: the grown cat went outside untouched, kitten and puppy gave up (BROKEN as wanted). Not passed: the bowl. The kitten gave up as it should, but was then 420 m from the bowl: the game had reset it during the order and set it down on its home lot (log). Who asked for the reset is not in the log. One possible reason, not proven, is the visit: the test room was in a house of other people, and a guest left alone loses its orders, but is reset and sent home only after 240 minutes, and less than an hour had passed. The log now names the visit, the running order and whether the game calls the spot safe. The litter box was not reached.

Built but not checked by a forced case: the walks to front door, mailbox and lot corners (the check only plans them), a real walk that is cut short on the way, carpet, rugs and doorways, and water or a step beside the carrier.
