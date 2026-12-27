# 2185. Buy-mode sell of a storage object gives the stored items back (containergiveback, 2026-12-22)

Status: built from code, checked statically and offline (`tools/selftest/containergiveback/run.ts`). One game run is
recorded for the simulated treasure chest only (PR job `r39-big01` at PR head 98bf2eede4, `docs/handoff/v037-switch-audit-1224.md`;
its result file is not in this repo). It ran the older move code; the per-item move of 2026-12-24 and the other containers have NOT RUN. Switch `containergiveback` (tuning `kContainerGiveBack`), default ON: it is an
improvement that extends an EA rule to objects EA left out, not a restored EA behavior, and ON because it is a clear improvement. Source
`mods/ts3fixes/src/ContainerGiveBack.cs`, check `Fixes.ContainerGiveBackCheck run|result` (`ContainerGiveBackChecks.cs`).

## How EA does it

- [verified, decompiled] `GameObject.Dispose` disposes the object's components; `InventoryComponent.Dispose` calls
  `Inventory.Dispose`, which is `DestroyItems`. So an object sold or deleted in buy mode takes its inventory with it, and
  the sale price does not include the items.
- [verified] EA gives the contents back for five containers: `Bookshelf`, `MetalMineralPotionDisplayCase`,
  `TerrariumDisplayCase` and the store `GardenStation` in their own `Dispose`, and `FishTank` in `OnHandToolDeleted`. The
  test is `LotManager.sIsBuildBuyModeOn`, a selected Sim, and `GetOwnerLot() == PlumbBob.SelectedActor.LotHome`; the move is
  `Inventory.MoveObjectsTo(Household.SharedFamilyInventory.Inventory)`. Only `Bookshelf` shows a notice.
- [verified] `TreasureChest`, `NectarRack`, `InsectTerrariumDisplayCabinet`, `ToyBox` and `PetToyCrate` have no such code.
  A player can store things in all of them: every `ItemComponent` lists `ITreasureChest` as a valid inventory, nectar
  bottles list `NectarRack`, the cabinet has Put Away Insects, `ToyBoxToy` (crafted toys derive from it) lists `ToyBox`.

## The rule with the switch on

A swap of `InventoryComponent.Dispose()` (method-body swap with an original stub). Only while
`LotManager.sIsBuildBuyModeOn` is set, and only for a container whose owner lot (`GetOwnerLot()`, else `LotCurrent`) belongs
to the active household, the stored items go to the active household's family inventory, one by one (`CgbMove`; what the
target refuses is destroyed, as in EA's `Inventory.MoveObjectsTo`; the family inventory refuses only
`ICanNotAddToFamilyInventory` objects). EA's dispose then runs on what is left, also after a reset.

Why not EA's loop (2026-12-24, static review):
- [verified, decompiled] `MoveObjectsTo` has no catch: when a remove or add listener throws, that item can be in neither
  inventory and the items after it are destroyed by the dispose. `CgbMove` catches per item.
- [verified] EA's add puts the item in the stack list before it sets the parent and calls listeners, so after a throw the item
  is usually already in the family inventory. It is kept then (the old code destroyed it). `Inventory.Contains` reads the
  parent, so `CgbHolds` looks in the lists. EA's load pass (`MakeChildrenParentConsistent`) repairs a parent not set yet.
- [verified] A throw before the item is listed (`StacksWith` on an item already there) gets one more try in a new stack.
  If both adds throw, the item is destroyed (kept, it would stay in the save without a parent).
- [verified, decompiled] EA's loop removes on the item's own stack (private `RemoveInternal`). `RemoveByForce` first searches
  for the stack with `StacksWith`, which can throw or say no and leave the item to be destroyed, so `CgbMove` calls the
  private remove through reflection (`RemoveByForce` only if the method is not there, or its call threw with the item still
  held by the container; [inferred] the method is in 1.69 too). A stack with no list is skipped. 28825 counts only a
  container that gave something back.
- An item the container no longer holds at its turn, or that another inventory holds after a remove or add, is left
  where it is: never added twice, never destroyed.
- `Destroy` of a refused item has its own catch: one throw does not end the loop or lose a saved reset. [inferred] the
  item whose `Destroy` throws may stay in the save without a parent.
- [verified] Crafted toys in use in the toy box (`PlayInToyBox`) were left behind and destroyed; they move now, as in EA's loop.
- An item still in the container after a failed remove is left to EA's dispose (which destroys it), so it is never in two
  inventories.

| Container | Given back | Left to EA |
|---|---|---|
| `TreasureChest` | everything | a chest with a treasure info key (a tomb chest spawns its treasure from it) |
| `NectarRack` | everything | a `Buyable` / `Tasteable` rack, or one that still holds generated stock (EA's `HasTreasure` test) |
| `InsectTerrariumDisplayCabinet` | everything | - |
| `Sandbox` | everything | - |
| `ToyBox` | crafted toys only (`CraftedToyBoxToy`) | the stock toys |

- "Belongs to the active household": the lot is its home lot, or a lot its `RealEstateManager` owns in full
  (`PropertyData.IsFullOwner`). [inferred] that covers a second home or vacation home; the home lot is EA's own rule.
- Why only crafted toys for `ToyBox`: [verified] a toy box fills itself with free toys when it is created
  (`PopulateInventoryWithToys`). Giving those back would hand out free toys on every buy-and-sell. EA guards the same thing
  for a pre-stocked bookshelf by taking the books' value off the shelf.
- `Sandbox` (added 2026-12-23): it starts empty, and only the order "Bury" puts things in: a child takes one thing from its
  own inventory. The sandbox does not note who buried it. So a thing a visiting child buried goes to the family inventory of
  the household that sells the sandbox, like the contents of the other containers. EA destroys it.
- `PetToyCrate` is left out for that reason: [verified] it stocks itself with the same kinds of pet toys a player can add,
  so stored toys cannot be told from the free stock.
- EA's own five on a second home are not covered: they destroy their items in their own `Dispose` before the component is
  disposed, so this hook never sees them. The wall mailbox (inventory lead L6) is not part of this either.
- No notice: three of EA's five paths show none, and the Bookshelf text could not be read offline to check that it fits
  other objects.
- Buy-mode undo and redo: safe, see "Undo and redo" below.
- Not a player order changed, no Sim involved. Lots of other households, community lots and live-mode destroys (fire,
  repo man, scripted deletes) are untouched.
- Cost: the hook goes in only when the switch is on at load. Outside buy mode it is one static bool test per disposed
  inventory component.
- Unbounded worlds: per-object work at dispose; nothing tied to world size.
- simler90's core mod: no patch of `InventoryComponent.Dispose` is known to us; not checked against its binaries.

## Undo and redo (2026-12-24, static)

- [verified] Undo and redo of a sale are safe: the native code re-places or hides the same object, it does not make a new
  one. A sold object is destroyed only when its undo entry is finalized (flush, a new command after an undo, or past 512
  entries).
- [verified] At `Dispose`, `GetOwnerLot()` returns the managed field `mOwnerLot`, which is still the home lot.
- [inferred] That `Dispose` runs before the buy-mode flag clears on leaving buy mode. If wrong, the items are destroyed as
  in the unmodified game (nothing is duplicated).
- [verified] The hook runs in the same `GameObject.Dispose` call as EA's `Bookshelf` move (`Bookshelf.cs:205`,
  `GameObject.cs:3496`, `:3611`).

## Counters

| Slot | Meaning |
|------|---------|
| 28824 | would: an eligible container with items, runtime switch off (EA's result kept) |
| 28825 | containers whose stored items were given back |
| 28826 | items that arrived in the family inventory |
| 28827 | errors (EA's result kept) |

28828-28829 are spare (28830-28833 are `fishfeeder`, docs/2129). The slots were taken by hand: the contributor counter
range is full (`tools/registry.ts reserve --contributor fixes` has no free block).

## Proof status

Forced repro `containergiveback-force`, queue `tools/harness/queues/force-containergiveback-1222.json` (the default
package: the switch is on at load, so the hook is in). The agent step `containergiveback_force`
creates a treasure chest owned by the home lot (SIMULATED: EA's chest class on the scrap model, buy mode's catalogue has no
treasure chest), stores two toy boats in it and destroys it with the buy-mode flag
set for that one call. Off must show `would` 28824 and both toys destroyed; on must show `fixed` 28825, both toys in the
family inventory and errors 0. Run state: see Status at the top.

`containergiveback-sandbox-force` (second job of the queue) does the same with a catalogue sandbox and two toys put in with
the call "Bury" ends with. It does not play the digging and needs a sandbox in the catalogue.
