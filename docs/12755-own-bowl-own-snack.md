# 12755. A saved roommate becomes a played Sim, and two orders share one record (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-22a). Source `mods/ts3fixes/src/OwnBowl.cs`, check `OwnBowlChecks.cs`. No tuning file changes, nothing of ours in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `roommatestays` | on | 125040-125042: roommates who lost the mark (off) / given back (on) / errors |
| `ownsnack` | on | 125050-125052: own choices at a mini fridge in the shared record (off) / with their own copy (on) / errors |
| `ownbowl` | on | 125060-125062: orders to feed the owner of a bowl in the shared record (off) / with their own copy (on) / errors |

## What happens

- **Roommate.** `RoommateManager.AddRoommate` does two things: it puts the Sim on the list of roommates and marks him "never selectable". A roommate who dies and is saved on the spot loses the mark (`ReapSoul.EventCallbackResurrectSim`, `Urnstone.KillSim.Cleanup`), but stays on the list. He gets no portrait, as the list decides that, yet he counts as a Sim you play: your setting for free will applies to him, for example. This is saved.
- **Mini fridge.** When a Sim decides on his own, `MiniFridge.HaveSnack.ConfigureInteraction` writes the drawn snack into the one definition that all such orders share. It is read after the line and the walk. Who decides in between changes it for everybody. Between ordinary Sims that is one snack for another. With a vampire about it can be plasma, which makes others nauseous. Orders from the menu have their own definition.
- **Pet bowl.** "Feed Rex" keeps its pet in the one definition of all bowls. The test of the order writes it, and it is read after the bowl is full. If you open the menu of Luna's bowl while the Sim is still on the way to Rex's, Luna is called to Rex's bowl. She then owns it, and her own bowl has no owner.

## The fix

- `roommatestays`: after both ways back the mark is set again if the Sim is alive, in the played family and on the list. The same is done for everybody on the list when a world is loaded (`RoommateManager.FixUp`), which heals old saves. A roommate who married into the family is taken off the list by the game and is not touched, nor is the Sim you control at that moment, nor a ghost.
- `ownsnack`: a Sim's own order gets a copy of the definition before the snack is drawn.
- `ownbowl`: an order to feed the owner gets a copy when it starts, with the owner its bowl has at that moment.

A copy is an object of the game's own class, as the menu makes it for each snack. Callbacks and tuning of the order are kept.

## Looked for, and left alone

A script listed every definition class of the game that is written outside its constructor. Of the orders with a pet or a small child:

- "Feed ... gourmet food" keeps the pet in the order itself.
- "Rock with ..." (`RockingChair.RockWith`) and "Put in crib" (`Crib.PutChildOnLotInCrib`) do write the child into the definition, but each menu makes a new one, and the tuning allows no Sim to choose them on his own.
- "Call pet" (`Sim.CallPet`) keeps only the list shown in the menu.
- The coffee bar snacks: the list is the same for every Sim.

The microwave, the drink synthesizer and others are in `orderowncopy` (another pull request). The two do not hook the same method.

Other pull requests on the same methods: `deathreactionend` and `agefreezekeep` (`Urnstone.KillSim.Cleanup`), `petcallorders` (`PetBowl.FeedPet.Run`). `unluckydive` and `rantgrace` hook the step of the death flower, which calls the reaper's rescue changed here. Each calls the code before it and none reads or writes the mark or the list of roommates, so the order does not matter.

simler90's core has the same code in all places changed here (method list and decompiled core compared).

Not covered: a roommate who comes back from the dead in another way, such as the Reanimation Ritual, until the next load. An order to feed a pet that was waiting in the queue is right as it is, because the game tests it again at its start.

## Test

`roommatestays-force`, `ownsnack-force` and `ownbowl-force`, with test Sims, a mini fridge and two pet bowls of the check's own, put in the garden of the home lot. All of them are taken away again.

- `roommatestays`: a test Sim becomes a roommate of the played family, is saved by the reaper, has a death broken off, and loads with the mark missing. Then he joins the family, is saved again and must be a played Sim. The reaper's walk and talk are left out.
- `ownsnack`: a snack is drawn for a Sim, then for a vampire until it is plasma, and the first order is read again. Nobody walks.
- `ownbowl`: a real walk to the first of two bowls. On the way the game's own test of the other bowl's order is asked. Read is which dog gets the order to eat.

## Result (2027-01-02, run multi-22a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `roommatestays` | A roommate saved by the Reaper, or whose death is broken off, counts as a played Sim, also after a load | Stays a roommate each time, and an old save is put right. A family member saved the same way is still played |
| `ownsnack` | A Sim on the way to a mini fridge ends up with the plasma drawn for a vampire afterwards | The Sim keeps the own snack |
| `ownbowl` | Rex's bowl is filled, and Luna is called to it | Rex is called. Both bowls keep their owners |

Forced: a test roommate, two dogs with two bowls and a mini fridge made for the check. The load step is called by itself, and for the fridge only the orders are read; nobody eats.
