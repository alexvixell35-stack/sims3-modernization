# 12366: things that vanish when a household moves or merges

2026-12-23, read in EA's code and built, **not run in game**. Code: `mods/ts3fixes/src/MoveChest.cs`. Four switches, all on by default (EA bug
fixes). Counters are would / fixed / errors. No number of our own.

## `packchestshare` (118501-118503)

- A move with furniture inside the town copies every object (`GameplayMovingModel.PackFurniture` -> `GameObject.CloneObjects`). Things marked
  `IDoNotDuplicateOnClone` (gems, metals, insects, fish, nectar, relics ...) are not copied: `GameObject.Copy` returns the thing itself.
- `Inventory.ImportContent` puts it into the new chest and sets `InventoryParent`. Nothing takes it off the old chest's list.
- The old chest stays in the old house. When it is destroyed, `InventoryComponent.Dispose` -> `Inventory.Dispose` -> `DestroyItems` destroys all it
  lists and never asks `InventoryParent`. EA destroys it when a family is placed there without furniture (`Lot.MakeLotUnfurnished`); selling it or
  bulldozing the lot destroys it as well.
- Fix: when `PackFurniture` returns, the old container drops each thing that certainly lies in another one: `InventoryParent` names a living
  container that lists it. The steps are those of EA's `RemoveInternal`, without the ones that act on the thing (flag, scene, `InventoryParent`,
  "taken out" event). Fish tanks and open windows are told; a treasure chest is not, its listener hands out finds.
- Old saves: the same rule once after each load. A thing that names no container (it stands in the world) is left alone.
- A chest that was not packed keeps what it holds. A cancelled move never reaches the packing.

## `mergecoins` (118504-118506)

`Household.HandleLastSimsDeath` destroys an emptied household with its ancient coins, unique-object marks, used keystones and finished household
opportunities. EA carries all four home from a trip (`MergeTravelData`). Just before that call they go to the household that takes the Sims (live
move: the context of `MoveFix.cs`; Edit Town: the two households of `GameEntryMovingModel.Apply`). A split empties nobody and changes nothing.

## `starmapkeep` (118507-118509)

The map reads only `Household.mOwnedMapToTheStars`, which no export writes. The reward is a trait of the buyer and is exported with him
(`TraitManager.AddElement`, `SimDescription.ExportContent`). After an import the mark is set when a member has it; also after a trip and a merge.

## `breedkeep` (118510-118512)

`PetManager.BreedName` is not exported. It is written under a key of ours and read back. What is already lost stays lost.

## Open

A family moved in Edit Town to no lot at all (clipboard) keeps EA's behaviour for coins. If EA's copying itself fails, it destroys the copies and
with them the things that came along; not touched. Household statistics of saved money (`mMoneySaved`) are not carried.

Repros: queue `movechest-1223`; save test `movechest-save`.
