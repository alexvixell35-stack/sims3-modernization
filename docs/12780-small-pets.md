# 12780. Two orders of small pets that end with nothing (2027-01-02)

Status: `petputdown` PASSED in game with the switch off and on (run multi-29e, 2 January 2027, Sunset Valley). `puppypee` PASSED with the switch off and on (run multi-29j, 2 January 2027, Sunset Valley). See "Game run". Source `mods/ts3fixes/src/SmallPets.cs`, check `SmallPetsChecks.cs`. No tuning file changes, nothing new in a save. Two bugs of the game. Mutation run: skipped.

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

`puppypee-force`: in a house where only steps lead out, a grown cat, a kitten and a puppy are told to go outside. The cat must walk out untouched by the fix. This is asked with the switch off, then with the switch on, before anything else. Then the kitten again beside a pet bowl, and again with a litter box in the room, first with the switch on, at the end with the switch off on new animals. So a fault in the set-up of bowl or litter box no longer hides the main answer. For these two cases cat and puppy are sent home, as they stand about a metre from the kitten. The bowl must stand less than 1.1 m from the kitten, with two places away from the bowl that the kitten can walk to; if its place has no room for that, the kitten is set down at another place of the same room. The litter box must be one the kitten has a way to. Before each order the check sets the visit the game has started for the animal (the house can belong to other people) to greeted, takes away the two alarms with which the game would send it home during the test, empties its orders and puts it back on its place if it has left it or stands where the game calls it unsafe. All three animals are made ready like this before the cat is asked. If a puppy or kitten is moved to another lot during the order, the off arm asks again, twice at most; in the on arm that is a failure. A cat that does not get done outside is a failure in both arms and is not asked again. The log says for each order where the animal walks, which visit runs, why the order ended and what came next.

## Game run

2 January 2027, run multi-29b, switch off:

- `petputdown-force`, passed: open ground, a free side beside a chair, kitten and small dog stay in the arms when shut in, later places with a way. Not passed: the closed-off place. The 24 chairs at 2.2 m left the Sim a way in (log), so the clicked place, the cut-short walk and the order with a closed-off place were not asked. Now the chairs stand closer (26 at 1.3 m, 32 at 1.6 m), at up to four places. That they close the place is not yet seen; the log says for each ring whether there is a way and how long it is.
- `puppypee-force`, passed: the grown cat went outside untouched, kitten and puppy gave up (BROKEN as wanted). Not passed: the bowl. The kitten gave up as it should, but was then 420 m from the bowl: the game had reset it during the order and set it down on its home lot (log). Who moved it was not known then; see the next run. The litter box was not reached.

2 January 2027, afternoon, run multi-29e:

- `petputdown-force`, passed in both arms. Off: kitten and small dog stay in the arms when shut in, the kitten also when the order's own place is closed off (BROKEN). On: all three are set down, done 3, errors 0 (FIXED). Open ground, a free side beside a chair, the clicked place and the cut-short walk are right in both arms.
- `puppypee-force`, not passed, switch off only. Kitten and puppy gave up, as wanted: the log has every way to the front door, the mailbox and the corners refused ("destination portal locked") while they had the order. The grown cat "gave up": its bladder was still low. So the run stopped before the bowl, the litter box and the switch on.
- The cat can use the steps: in the morning run it went out from the same place and got done, and this time too it stood outside at the end. No failed way of the cat is in the log. So neither steps nor a door held it. The likely cause is a mistake of the check, read in the code (`Sim`'s change of room, `VisitSituation.Create`, `GuestLeftAlone.Init`). The check ended the cat's visit just before the order. At the first change of room with nobody at home the game makes a new visit of a guest left alone, and that cancels every order on this lot and sends the animal home. It fits both runs: the morning check did not touch the visit, and in the afternoon kitten and puppy were still being sent home as guests left alone after the cat had its order (log). Not confirmed by a cancel reason: the log of this run has none.
- Who moves the kittens and puppies home, proven by the call stack in the log and the source of NRaas Overwatch: its stuck check. More failed ways than its limit at one and the same point over more than 30 game minutes, and it puts the animal in a safe place. It is not the game and not this fix. The test animals ran into it because they failed to walk home again and again while the cat was being asked. Kitten and puppy were put back and asked a second time; that time neither was moved, and both gave up again.

Repaired after this run (it held in multi-29f, see below): the visit of each animal is kept and set to greeted, so the game makes no new one. Greeted alone would not last: an alarm of the visit looks every ten minutes who is at home and makes the animal a guest left alone again. So the check takes away this alarm, and the one that ends a late visit, from the test animals' visits. The log must say `AlreadyGreeted` before the cat's order (in an empty house there is no visit); the minute Overwatch takes is waited out, and the animal then stands a centimetre aside (each animal has its own shift, so never the same point twice running), which starts its count anew; no wait after an order without a litter box; the log lines named under "Test". The verdict is as strict as before.

2 January 2027, second shared run of the afternoon, multi-29f, `puppypee-force`, switch off only:

- Passed: the grown cat went outside and got done (bladder 100), not touched by the fix; kitten and puppy gave up (BROKEN as wanted). The cat's visit stayed `AlreadyGreeted` all the way, no order was cancelled and no animal was moved. So the repair of the visit holds. That the ended visit was the cause in multi-29e fits, but no cancel reason was ever logged for that run.
- Not passed, a fault of the check: the pet bowl landed more than 1.1 m from the kitten. The run stopped there, before the litter box and the switch on. Read in the code: the check let the game choose the place, in the whole room, and the game's search by default prefers empty tiles and begins in any direction. From the log: the puppy stood 0.95 m from the kitten. In multi-29b the same step had found a near place, so it was luck. Which object or tile turned the search away is not logged.

Repaired after this run, not yet run again: see "Test" for the new order and the two placements. The log now names the distance of bowl and litter box. The verdicts and the 1.1 m are as strict as before. Going through the later steps also showed: the litter box was placed anywhere in the room and asked only afterwards whether the kitten has a way to it, and for a moment it stood on top of the kitten. It now comes into the world at its place, and up to twelve places are tried.

Built but not checked by a forced case: the walks to front door, mailbox and lot corners (the check only plans them), a real walk that is cut short on the way, carpet, rugs and doorways, and water or a step beside the carrier.

## Run of 2 January 2027, multi-29j

Sunset Valley, a house where only steps lead out. All four animals are told to go outside with a full bladder.

| Case | Off | On |
|---|---|---|
| Kitten | gave up | relieved indoors |
| Puppy | gave up | relieved indoors |
| Kitten beside a pet bowl | gave up | stepped away from the bowl, relieved there |
| Kitten with a litter box in reach | gave up | used the box |
| Grown cat | walked out, not touched | walked out, not touched |

Counters with the switch on: done 4, errors 0. Not forced: carpet, rugs, doorways.
