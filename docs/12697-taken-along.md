# 12697. What a trip or a move loses: the quality of honey, the friendship with a bird (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2414a and solo-2414c). Sources `mods/ts3fixes/src/TakenAlong.cs` and `TakenAlongChecks.cs`. No tuning file changes.
Two bugs of the game and a repair of our own `woohoosnap` / `blockeduse` (last section). Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `honeykeeps` | on | 122900-122903: quality or shell price lost at the export (off) / put into the new thing (on) / errors / bottles that kept their message |
| `birdfriend` | on | 122910-122912: friendships lost at the export (off) / put back (on) / errors |

## What happens

A trip, a move to another town and the library make new objects. Each writes its state with `ExportContent`, and the new one reads it with `ImportContent`. What is not written is gone.

- **Honey and beeswax** (`Ingredient`). The game writes the name and two marks, not `mQuality`. Plants keep their quality in `PlantableComponent`, which writes it; these two have no such component. Every jar that was not of normal quality comes out normal. Perfect honey then costs a quarter, and it makes food less filling.
- **Sea shells and bottles** (`Seashell`, `MessageInABottle`). The shell writes its kind and two other values, not `mPrice`. A new shell gets its price only from the spawner. So a shell or bottle from a pocket is worth nothing afterwards, unless a Sim with the finished Pearl Diver challenge had raised its value (that value is written).
- **Message in a bottle** (`MessageInABottle`). Neither the number nor the text of its message is written. The new bottle draws another message, also in place of the one about Plumbob Island.
- **A large bird** (`SimDescription.GameObjectRelationships`). The liking between a Sim and a parrot, macaw or cockatoo is kept in the Sim's description, and that list is not written. In the new town it starts at 0. A bird in an open cage outdoors flies away for good unless someone in the household likes it enough (`kLTRLikingToNotFlyAway` of `MinorPetBirdLarge`).

## The fix

- `honeykeeps`: the quality is written under a key of our own, only for an ingredient without `PlantableComponent` and only when it is not normal. Every sea shell and bottle with a price writes it, and the bottle also the number of its message.
- `birdfriend`: the bird writes the ids of the Sims who like it, and how much. It is the bird and not the Sim, because the household, each pocket and the house have their own table of object ids (`HouseholdContents.StoreInventory`, `Lot.ExportContent`), so a place in the Sim's table would mean nothing. The household is always read before pockets and house. `Household.sOldIdToNewSimDescriptionMap` gives the new Sim for an old id, and it is emptied only after them (`Household.PostImport`, one exception below). On a trip the id stays the same. Who does not come along is left out. The days of fading count from the arrival.
- A house placed from the library while its family still lives in town brings a copy of the bird. The family knows the first bird, so nothing is added for the copy.
- Without our keys everything is as the game has it. The keys hold plain numbers, and the game never asks for them. The copy tool of buy mode gives a normal jar, as before.
- The hooks sit on `Ingredient`, `Seashell` and `MinorPetBirdLarge`. Other fixes hook `GameObject` for the same export; they run inside these and use other keys.

Not covered:

- What was lost on earlier trips stays lost.
- **Cars.** Their liking is lost the same way and starts again at the value given by the price. `Vehicle` has no export of its own, so this would need a hook that runs for every object of every export.
- A family kept in the game's old in-save bin (`Bin.StoreHousehold`) and placed in a later session: the map of ids is gone by then, so a Sim who got a new id is not found. The same goes for a bird in a Sim's own pocket when a family from the library is merged into another family: there the game empties the map before the pockets are read.

## Test

`honeykeeps-force` and `birdfriend-force`, each in one step with the game's own export and import between an old and a new object. No trip is made. `honeykeeps` also sends two bottles and a sea shell. Their new objects start with a price of 0, as an import makes them. Normal honey and a perfect apple must arrive unchanged in both arms. `birdfriend` sends the bird three times: to a Sim with a new id, to one with the same id, and as a second copy in the same town, which must stay at 0.

## Repair of our own: out of bed after a load

`woohoosnap` and `blockeduse` can put a Sim on the closed side of a double bed (wall or furniture). Which Sims these are was kept in memory only. After a save and a load while the Sim lay there, `GetOutOfBed` got the answer "closed", a double bed has no change of sides, and every order that needs standing up ended with the route fail animation. Only moving the bed or a reset helped.

Now the Sims who lie in a bed when a load ends are noted (`BuBedsLoaded`). When one gets up and its own side is closed, not by a Sim, it may leave, and it is remembered as after a snap, so it comes back into the room when its next route fails. A single bed changes sides by itself and is left to the game. No new switch: it goes with `woohoosnap`, `woohoosnaphh`, `blockeduse` and `blockedusehh`. Nothing is saved. It cannot know who closed the side: a Sim who was walled in on purpose while in a double bed also gets out after a load.

Test: `woohoosnap-bedload` (1 Jan 2027, not yet run in game). A Sim goes to bed, a bookcase closes that side, the event of a finished load is run, and the Sim is told to get up. No game is saved or loaded in it.

## Result (2027-01-01, runs solo-2414a and solo-2414c)

Sunset Valley, simler90's core installed. No errors counted.

| Part | Off | On |
|---|---|---|
| `honeykeeps` | Perfect honey and beeswax arrive normal and cheaper; bottles lose text and price, a shell its price | All keep quality, price and text. Normal honey and a perfect apple are the same in both |
| `birdfriend` | A liking of 60 for the cockatoo is 0 after the move | It stays 60. A second copy of the bird in the same town stays at 0 |
| Out of bed after a load (no switch) | The game calls the side closed | The side is open for that Sim, who gets up and can walk in the bedroom |

Forced: the things and the bird went through the game's own packing and unpacking. For the bed, a Sim really lay down and really got up, but the load was only its event. No game was saved and no family moved. Not seen in a natural run.
