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
- Old saves: once per load, right before EA's `Inventory.UpdateInventoryDataStructure` (a post-world initializer). That step puts every listed
  thing whose `InventoryParent` is another container back into the list it reads: a gem on a table returns to the old chest, and of two chests
  the one read last becomes the holder. The old chest therefore also drops a thing that stands in the world (no container, not in an inventory).
- If a load without the fix already named the chest of an empty house as holder, the household's own container keeps the thing (played family
  first, then any household, then nobody). A gem such a load already took off its table is only in the old chest and stays there.
- EA never packs a treasure chest: it is a buydebug object and `Lot.CanObjBePackedOrSold` refuses it. It stays in the old house with all it holds, with
  and without the fix. The display case for gems (Supernatural) is packed; the repros use it.
- A chest that was not packed keeps what it holds. A cancelled move never reaches the packing.

## `mergecoins` (118504-118506)

`Household.HandleLastSimsDeath` destroys an emptied household with its ancient coins, unique-object marks, used keystones and finished household
opportunities. EA carries all four home from a trip (`MergeTravelData`). Just before that call they go to the household that takes the Sims (live
move: the context of `MoveFix.cs`; Edit Town: the two households of `GameEntryMovingModel.Apply`). A split empties nobody and changes nothing.
If the receiving household is made during the move, it is the one on the target lot, or the one another mover is in already.

## `starmapkeep` (118507-118509)

The map reads only `Household.mOwnedMapToTheStars`, which no export writes. The reward is a trait of the buyer and is exported with him
(`TraitManager.AddElement`, `SimDescription.ExportContent`). After an import the mark is set when a member has it; also after a trip and a merge.

## `breedkeep` (118510-118512)

`PetManager.BreedName` is not exported. It is written under a key of ours and read back. What is already lost stays lost.

## Open

A single Sim split off in Edit Town to the clipboard as the last of the household loses the coins. If EA's copying itself fails, it destroys the copies and
with them the things that came along; not touched. Household statistics of saved money (`mMoneySaved`) are not carried.

Repros: queue `movechest-1223`; save tests `movechest-save`, `movechest-world-save`.
