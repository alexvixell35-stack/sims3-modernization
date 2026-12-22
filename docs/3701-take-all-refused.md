# 3701. Inventory Take All loses stacks the Sim cannot carry (takeallrefused, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `takeallrefused` (tuning `kTakeAllRefused`), default ON: EA bug fix.
Source `mods/ts3fixes/src/TakeAllRefused.cs`, check `Fixes.TakeAllRefusedCheck run|result` (`TakeAllRefusedChecks.cs`).

## The bug

- [verified, decompiled `UI`, `Sims3.UI.Hud.InventoryPanel.OnTakeAllButtonClick`] Take All removes each stack from the open
  container (`TryRemoveStackFromInventory`) and then calls `TryAddNewStackToInventory` on the Sim's inventory, ignoring its
  result.
- [verified, `Sims3GameplaySystems`, `InventoryModel.TryAddNewStackToInventory` -> `Inventory.TryToAddStack` / `CanAdd` /
  `ValidForThisInventory`] the Sim's inventory refuses an item whose `ItemComponent` does not list `Sim` as a valid
  inventory, or whose `CanAddToInventory` refuses.
- Such items can sit in containers: `FamilyInventoryItem` items (bunk beds, `MultiGameObjectBase` group stations, the store
  chocolate fountain) are valid in treasure chests and display cases; `DataDisc` refuses another lot's inventory.
- [verified, `Inventory.TryToRemoveStack` -> `RemoveInternal`] a removed stack's objects are put back in the scene out of
  world. A refused stack is then in neither inventory: lost.

## Fix

A swap of `InventoryPanel.OnTakeAllButtonClick` (UI.dll; the repo already patches UI.dll, e.g. `CASClothingRow`,
`HudCompetitionPanel`), made only when the switch is on at load. The class is internal, so it and its two inventory fields
are looked up by name; a miss is logged and nothing is patched. Each stack is first tested with EA's
`CanAddNewStackToInventory` on the Sim's inventory; a refused stack stays in the container. If the add still fails after
the remove, the stack is put back into the container with EA's `TryAddNewStackToInventory`. Every stack the Sim can take
moves as in EA. The player's click is honoured for every item that can move; nothing is moved elsewhere.

- Scope: the active household's inventory panel. No teleport, fake or save change.
- Overlap: no other ts3fixes hook on this method; simler90 does not patch UI.dll here.

## Counters

| Slot | Meaning |
|------|---------|
| 35808 | would: stacks EA's Take All would lose (switch off at runtime) |
| 35809 | fixed: refused stacks left in the container |
| 35810 | put back after a failed add |
| 35811 | errors (a stack lost anyway) |
| 35812 | Take All clicks seen |

35813-35815 spare.

## Proof status

Forced repro `takeallrefused-force`, queue `tools/harness/queues/force-takeallrefused-1222.json`. The agent step
`takeallrefused_force` puts one apple into the household's family inventory, takes `Sim` off its valid inventories with EA's
`RemoveTypeFromValidInventories` (a stand-in for a bunk bed in a chest), points the HUD panel's container at the family
inventory and runs EA's Take All handler once, off then on. Off must leave the apple in neither inventory with `would` 35808
up; on must leave it in the family inventory with `fixed` 35809 up; errors 35811 at 0. Built from code, not yet run in game.
