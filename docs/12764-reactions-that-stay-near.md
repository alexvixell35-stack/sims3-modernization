# 12764. Reactions that stay near (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-25a and multi-25d). Source `mods/ts3fixes/src/ReactChase.cs`, check `ReactChaseChecks.cs`. No tuning file changes, nothing new in a save, nobody is moved. Mutation run: skipped.
A fault of the game.

| Switch | Default | Counters |
|---|---|---|
| `petreactstay` | on | 125240-125246: walks past the limit (off) / ended there (on) / errors / walks looked at / of the walks past the limit: target left the lot / further away / too long. 125247: errors of both switches before it was known whose order it is |
| `followlimit` | on | 125250-125256: the same |

## What happens

In a long test run the family dog ran one reaction (`PetReactions.ReactNeutralPet`) for more than 20 game hours, from home to another lot across the town, until energy was at -100 and hunger at -68.

`RoutingComponent.RouteToDynamicObjectRadius` walks to a target that may move. The way is cut into pieces of one metre. After each (`SimSteeringAdaptor.HandleEventSegmentComplete`) the game plans the way again if the target went more than 3 m. Nothing ends this while the target keeps ahead: no time, no distance, no lot. The three pet reactions pass no callback that could stop it.

Why exhaustion did not stop the dog: passing out is put in the queue with the priority High. The logged reaction had the same priority, and an order only makes way for a higher one. So it waited behind the walk. Reactions with High come for example from a burglar, a birthday and a medical emergency. A reaction to a smelly Sim has a lower priority: it has no end of its own either, but exhaustion can interrupt it. Who the dog in the log ran after is not known.

## The fix

One hook at that place. It looks only at the orders below and only at walks that follow something. The walk ends where the Sim or pet is when the target

- has left the lot it was on at the start and is more than 10 m away,
- is more than 15 m further away than at the start and has itself gone that far (a way round a building is no reason), or
- went more than 5 m from its first place and the follower has come no nearer for 15 minutes (pet reactions) or 30 minutes (the others).

The time starts again whenever the follower is 3 m nearer than ever before. So a child under curfew whose parent is 200 m away still gets there. A chase without end still stops, because it gets no nearer. A ride in a car or boat does not count as time.

The order then goes on as after any walk that failed: the pet plays its reaction where it is and a child under curfew goes home by itself. Many of the others give up. Some go on where they stand, as in the game after a failed walk: the pet gives birth there, the cane scene is played, the Simbot waves and introduces itself. The policeman still starts his talk. Somebody in a car or boat is not stopped before getting out.

## The callers

57 places use this walk. Which ones got the limit:

- **Pet reactions**: all three, always (`petreactstay`).
- **Orders the game gives** (`followlimit`): child under curfew, ask to behave, play pretend, vaccination, reaction to a contraction, a pet about to give birth, the introduction of a Simbot, the phone photo of a celebrity, reaction to a burglar, dancer to the host, police at a teen or keg party, the cane, the dog with the newspaper, waiting for a drink somebody else ordered, autographs, celebrating, the crowd at a medical emergency. Not when it is the player's own order.
- **Only when somebody does it by itself** (`followlimit`): shoo a stray, scare, watch a pet's tricks, watch a comedy show, a pet looking at an occult Sim, alien scan and brain power, watch a role animal, watch a wild horse.

Left as they are:

- must reach the target: put out a burning Sim, the firefighter's two walks, deliveries, the drink for a gig, a Sim called over, a date who comes back, the phone box, the imaginary friend, a foal and its mother, a carried child or pet, the renovation's owner, the answer to a love proclamation, and the parents who break up a party (`BreakUpParty`, also changed by other fixes),
- the target cannot lead anybody away: keg, stage, bed, swimming, shark, wild horse at 30 to 60 m, the protest and its organizer,
- have a limit of their own: `PetFollow`, the garden gnome.

Not covered: a pet or Sim that is ridden or carried follows as before. The policeman's talk walks to the Sim by itself, and that walk has no limit from this fix.

## Test

`petreactstay-force` and `followlimit-force`. Simulated: the target does not walk, it is set some metres further on towards another lot whenever the follower comes near. The order, the walk and what follows are the game's. First the target stays and must be reached. `followlimit` also checks that the same order from the player keeps following. Only the walks of the two test Sims count for the verdict. The time rule is checked with made-up numbers, because no walk in the test is long enough: a target 200 m away can be reached, a chase without end is over after the limit, and a way round is no reason to stop.

## Result (2027-01-02, run multi-25a and multi-25d)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `petreactstay` | A dog reacts to a Sim on its home lot. She leaves, and 35 minutes later it still follows, 90 m from where it began | It stops 4 minutes after she has left the lot, after 17 m. When she stays it reaches her as before |
| `followlimit` | A Sim who is to ask another to behave still follows her 35 minutes after she has left the lot | He stops at once when she has left the lot. The same order from the player still follows |

Forced: the target did not walk, she was set further on whenever the follower came near. The limits for time and distance were checked with made-up numbers; in the game both stopped because she left the lot. `petreactstay` was not reached in the first run, because the game allows this reaction of a pet on its home lot only; the check was corrected, the fix was not changed.
