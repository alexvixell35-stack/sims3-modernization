# 8980. Seed and pedestal follow-ups (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SeedPedestal.cs`, checks in `SeedPedestalChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `plantedseed` | on | 76100 / 76101 / 76102 | a planted seed leaves the inventory also while its stack is being dragged, and is not dropped back into one |
| `pedestalcancel` | on | 76103 / 76104 / 76105 | a cancelled "Purchase Custom Outfit" does not count as an outfit bought |

76106-76129 are spare.

## plantedseed

- Cause: before the plant is made the seed is taken out of the inventory, and a refusal is not looked at. It is refused while the stack is marked as held by the mouse.
- When: The seed is planted and still listed; dropped into another inventory it is listed there. When the plant dies the seed is destroyed with it and the list keeps a dead entry.
- Fix: When the seed is still in the inventory after EA's method, it is taken out with EA's own RemoveByForce, because the next line makes the plant out of it in any case. Nothing changes for the order: the Sim plants the seed. The player may still hold the stack with the mouse, so a drop leaves out seeds that were planted in the meantime.

## pedestalcancel

- Cause: after the trip through Create a Sim the event "outfit bought" is sent in any case, also when the player cancelled or could not pay. The money is taken only when he accepted.
- When: Open it, cancel: the "buy an outfit" task and the trendsetter record count it.
- Fix: EA's method with one change: the event is sent only when the player accepted. The answer of Create a Sim is cleared in the middle of the method, so a hook around it could not know it. Outfits bought without Create a Sim are not touched.

## Overlap

- fix/menuguard1222 (#1710) also swaps `InventoryModel.TryInsertNewStackAt` and `TryAddNewStackToInventory` (`dragrefused`: items that another inventory still holds). This branch leaves out something else, planted seeds, which are in no inventory. The swaps stack, in any order: both only shorten the list. The dead entries that already exist are cleaned by #1710.
- `outfitidxsync` hooks `HudModel.NotifySimChanged`; the pedestal's method still calls it at the same place, so it works there too.
- simler90's core mod changes none of these methods (its code was compared with EA's for each class).

## Looked at and left alone

The other open points of the two lists:

- The outfit check that is off by one in five places: `outfitidxsync` (#1200) already covers all five.
- A refused drag that lists an item twice: `dragrefused` and `onelist` in #1710.
- Consigned items that come home from a trip without a menu: `consignreturnhh` (#1191) already covers it, for all four registers.
- A consigned item given back without a mailbox: the family inventory takes everything a Sim's inventory takes and has no limit, so the ignored answer is always yes.
- `Inventory.TryToMove` with a broken entry in the target stack: needs an entry without an object, and #1710 removes those at a load and puts the item back when an add ends with an error.
- `Inventory.StackStateChanged` for an item it does not hold: the only caller asks first whether the rock is in an inventory, and it is always that Sim's.
- A stack that an NPC throws away item by item: one stack holds one kind of thing, so either all of it is thrown away or nothing.
- The order inside a mixed stack: harmless, only which item comes first.
- Some rare seeds cannot be consigned, so the list tells which unknown seed is which: may be meant.
- `Plan Outfit` at a dresser or in the fairy house also sends its event after a cancel: that one is called "planned an outfit" and not "bought", so it is left.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
