# 12660. What a Plumbot loses on a trip (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2370a). Source `mods/ts3fixes/src/PlumbotTrip.cs`, checks in `PlumbotTripChecks.cs`. No tuning file changes, nothing new in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `botchipslots` | on | 121420-121422: merges that lose slots (off) / slots taken over (on) / errors |
| `botmaker` | on | 121430-121432: merges that lose the maker or the outfit name (off) / put back (on) / errors |
| `botwishtrip` | on | 121440-121442: lifetime wishes about to be ended (off) / kept (on) / errors |

## What happens

A Sim who travels is written out and read in as a copy. On the way home that copy is merged into the Sim at home (`SimDescription.MergeTravelInformation`). The same merge can run on arrival, for a Sim the travel world still knows from an earlier trip.

- **Chip slots.** The copy carries the number of slots both ways (`TraitChipManager.ExportContent` and `ImportContent`). `MergeTravelData` does not take it over. It adds the new chips with `AddTraitChip`, and does not read the answer. So slots unlocked on the trip are locked again. `AddTraitChip` tests `slot <= mNumTraitChipSlots` with slots counted from 0, so a chip added in the first new slot stays, in a slot that counts as locked. Chips added in the slots after it are refused and gone. The same happens on arrival when the slots were unlocked at home between two visits to the same place. The old copy there refuses such a chip, and on the way home the merge then takes it out of the Sim at home too, because the copy does not have it.
- **The maker.** The copy carries `CreatorSim` both ways too. The merge throws the robot data of the Sim at home away and fills new data through `CASRobotData.Clone`, which copies five fields but not `CreatorSim` and `CustomOutfitName`. Selling the Plumbot (`ServoBotPedestal`) then gives its maker no skill and no credit, and a Sentience chip put into a perfect one no longer earns the Parent of Robotics statue.
- **The lifetime wish.** The copy carries only the kind of occult, not the `OccultRobot`. The order on the first arrival in a world, read in the code:
  1. `GameStates.ImportTravellingHousehold` makes the Sims and calls `VacationArrival`, which calls `Sim.OnBecameSelectable`. That builds the wish manager from the export, with the lifetime wish in its place.
  2. `LiveModeState.Startup` comes later. Near its end it calls `OccultManager.RestoreOccultIfNecessary`, which starts a task that waits and then adds the occult again.
  3. `OccultRobot.OnAddition` calls `SetupInstantiatedSim`, which calls `RemoveExistingLifetimeWish` for every Plumbot.

  The other place that restores occults, `Sim.Startup`, is one of the steps after the world load, which run after step 1 as well. Nothing adds the wish back, and choosing the same wish again does nothing, because the description still names it. The wishes of the trip go home with the copy, so the loss does too.

  A second visit to the same world in the same save does not lose the wish this way. (Corrected 1 Jan 2027: it can still be lost in another way, because the copy that is thrown away takes the effects of the chips along. `chipsstay`, docs/12701, #2418, is about that.) `ImportTravellingHousehold` finds the Sim in `Household.PreviousTravelerHousehold` and merges the copy into that old description, which still has its `OccultRobot`. `RestoreOccultIfNecessary` then only calls `FixUpOccult`, which starts the effects.

## The fix

- `botchipslots`: before the game merges the chips, the number of slots is raised to that of the copy with the game's own `UpgradeNumTraitChips`. It never goes down.
- `botmaker`: after the merge the maker and the outfit name are put into the new data, from the copy, or from the Sim at home if the copy has none. `Clone` itself is left alone: the clone potion uses it too, and nobody built that double.
- `botwishtrip`: while the game restores the occult of a Plumbot with a Sentience chip, its lifetime wish is set aside and put back after, with its progress. A Sim who becomes a Plumbot, and one without that chip, lose the wish as before.

Not covered: what was lost on a trip that is over. NRaas Traveler calls the game's own merge (`SimDescriptionEx.MergeTravelInformation`), so `botchipslots` and `botmaker` should work with it too. That was read in its source, not run.

## Test

`botchipslots-force` and `botmaker-force`: two Plumbots stand for the one at home and its travel copy, and go through the game's whole merge in one step. `botwishtrip-force`: a Plumbot made one step before gets a lifetime wish, its list of occult objects is emptied as reading in a copy leaves it, and the game's own restore runs as on a first arrival, first without and then with a Sentience chip. The trip itself is not made.

## Result (2026-12-31, run solo-2370a)

Sunset Valley, simler90's core installed. All checks passed, no errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `botchipslots` | A Plumbot with 3 chip slots gets 5 on a trip and a chip in the fifth | Back to 3 slots at home, the new chip is gone | 5 slots, the chip still in place |
| `botmaker` | A Plumbot built by your Sim comes home | Nobody is known as its maker | Your Sim is still its maker |
| `botwishtrip` | A Plumbot with a Sentience chip arrives in a world for the first time | Its lifetime wish is gone | The wish is still there |

Without a Sentience chip the wish ends either way, as the game wants. Forced: the merge after a trip and the set-up on arrival are run by the test, not a whole trip. Not seen in a natural run.
