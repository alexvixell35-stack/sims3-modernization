# 12366: things that vanish when a household moves or merges

2026-12-23, read in EA's code and built, **run in game in part** (last section). Code: `mods/ts3fixes/src/MoveChest.cs`. Four switches, all on by default (EA bug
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
- Old saves: once per load, right before EA's `LotManager.CleanupObjectsNotOnLot` (a post-world initializer). Two EA steps bring a gem on a table back
  into the old chest, also without any mod:
  - `Inventory.UpdateInventoryDataStructure` puts every listed thing whose `InventoryParent` is another container, or none, back into the list
    it reads. Of two chests the one read last becomes the holder.
  - `CleanupObjectsNotOnLot`, earlier, takes everything that names a container out of the world and flags it as lying in one. With NRaas ErrorTrap
    the gem does name the old chest by then: `CheckGameObject` -> `Inventories.CheckInventory` runs for each object as it is loaded and gives a listed thing
    without an `InventoryParent` the listing one. Overwatch's nightly inventory cleanup does the same in a running game.
- The old chest therefore drops a thing that stands in the world: no container, or this very chest although the thing is in the world and lacks the
  in-inventory flag (EA's `AddInternal` never leaves that state; a Sim's pocket is left out). The thing itself is only told that it is in no container.
- Once a load without the fix has put the gem back, it is saved like one the player left in the chest. Such saves can't be told apart and stay as they are.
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

## Game runs (2026-12-23)

- `packchestshare-force`, `packchestshare-world-force` (r22-mch3) and `movechest-save` (r22-mch1b): passed.
- `movechest-world-save` (r22-mch2b): **failed**, the gem was back in the old case and the repair wrote no line. The repair ran before
  `UpdateInventoryDataStructure`, after ErrorTrap (loaded in that game) and `CleanupObjectsNotOnLot`, and took the gem for one that lies in the case. The order is
  read from code; no run logged the gem's state at each step. Repaired by the earlier hook and the second condition above; **not run again yet**.
- The test is right: a player gets the same save by setting up a moved gem and saving before the next load. It covers the way with ErrorTrap only.
