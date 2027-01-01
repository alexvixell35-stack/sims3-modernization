# 12718. A ghost, a favourite food and a doll that a trip takes away (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-01b). Source `mods/ts3fixes/src/GhostTrip.cs` (checks: `GhostTripChecks.cs`). No tuning file changes, nothing new in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `ghosthomecoming` | on | 123590-123592: ghosts of the family deleted on the way home (off) / kept (on) / errors |
| `foodbeforebite` | on | 123600-123602: favourite foods lost (off) / brought home (on) / errors |
| `dollstays` | on | 123610-123612: dolls taken away from their owner (off) / left with him (on) / errors |

## What happens

- **A played ghost who changed age on the trip.** `GameStates.ImportTravellingHousehold` destroys the old body at home when the age differs and sets `CreatedSim` to null; the new body comes later, in `PostTravelingFixUp`. A played ghost carries his own gravestone in his pocket (`Urnstone.SimToPlayableGhost`). The pocket goes with the old body. `Urnstone.Dispose` then finds a Sim without a body and disposes the Sim himself: out of the family, career and family tree gone. The game's rescue for gravestones in pockets (`AddUrnstonePendingRemovals`) sits in `Bin.ImportSim`, which is left out for a Sim who changed age. When he is the last traveller in the list, `simDescription.Household` is null right after that and the import of the family inventory fails. From the code, not seen.
- **A Sim who became a vampire or mermaid on the trip.** The turning notes the favourite food in `OccultManager.PreviousFavoriteFood` and sets vampire food or kelp. At home `CopyCoreFileds` copies the new food, but `MergeOccults` only sets the kind. When the kind is built at home, `OnAddition` finds no food from before and notes vampire food or kelp as such, and the cure gives that "back".
- **An imaginary friend doll.** The whole family is exported. Abroad each Sim who stayed home is disposed in list order, each traveller's pocket is read in the same order. When the owner of the doll stands before the carrier, `ImaginaryDoll.ImportContent` finds no owner and calls `ResetOwnership` before it reads bond, pattern and state. The way home writes owner 0. A child can't start a new bond, only a toddler.

## The fix

- `ghosthomecoming`: a gravestone that is disposed while the game travels lets go of its Sim first (`DeadSimsDescription` = null) when that Sim is on the game's own list of those who get a new body (`mSimDescriptionAgedUpFixUp`). His real stone comes home in the travelled pocket. Every other ghost is disposed of as before. It works before or after the hook of `ghostgravecache` on the same method, which only empties its own list. simler90's core clears the stone itself, then there is nothing left to do here.
- `foodbeforebite`: after `MergeOccults` the food from before is taken over from the travelled copy, when none is noted at home, the Sim is a vampire or mermaid now, and his favourite food is the food of that kind. After a cure on the trip nothing is taken over.
- `dollstays`: before `GameStates.LeavePetUrnstonesAtHome`, the step that leaves gravestones of pets at home, a doll in a traveller's pocket goes into the pocket of its owner when he lives in the family, has a body and stays home. When he travels too, or the doll has no owner, it goes along. It also runs without Pets.

## Not covered

- A ghost, food or doll already lost in a save.
- A doll whose owner lives in another household, or has no body at the moment of leaving.
- The gravestone of another dead Sim in the pocket of a traveller who changed age: it is handled as before.

## Test

`ghosthomecoming-force`, `foodbeforebite-force` and `dollstays-force`. No trip is made: the travel data is set for a moment and taken away again. The first makes two played ghosts with their stones, enters both as travellers on the way home, puts one on the game's list and destroys both bodies as the way home does. The second lets a Sim turn, merges her into a second one with the game's own calls and cures that one. The third calls the game's own step before a trip. That the doll loses its owner abroad is read from the code and not shown by the test.

## Result (2027-01-01, run multi-01b)

Sunset Valley, simler90's core installed, in one game together with 11 other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `ghosthomecoming` | A played ghost who gets a new body on the way home is deleted: no Sim, no family, no career | Still a Sim, in the family, with a career. A ghost who was really deleted stays deleted |
| `foodbeforebite` | A vampire and a mermaid made on the trip and cured at home like vampire food and kelp | Both like pancakes again, as before. A food already on record at home is kept |
| `dollstays` | The doll goes on the trip with the carrier, the child stays at home | It stays with the child, bond as before. It still goes along when both travel |

Forced: the game's own steps before and after a trip were called with test Sims. No real trip was made.
