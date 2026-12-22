# 5100. Lemonade Stand Stock: ingredients moved with TryToMove (lemonstock)

2026-12-22. Built from code; offline checks pass; not yet run in game.

## Bug [verified, decompiled LemonadeStand.Stock, Inventory]
- `Stock.Run` (after the route and the stock animation) moves each ingredient of the Sim that a stand drink needs (`LSDrinkInfos[].mRequiredIngredient`) with:
  `stand.Inventory.TryToAdd(item); sim.Inventory.TryToRemove(item);`
- `TryToAdd` does not check the item's current inventory. It adds the item to the stand's stack and sets `InventoryParent` to the stand.
- `TryToRemove` from the Sim then clears the item's InInventory flag, adds it back to the scene and sets `InventoryParent` to null. The item stays in the stand's stack list.
- Result: an item that is in the stand but not flagged as in an inventory and with no parent ("half-removed"). Selling still finds it (it walks the list); code that trusts the flag or the parent does not (item disposal, inventory validation on load).
- The add result is ignored. With a full stand (`NumSpacesAvailable` 0) the item leaves the Sim and is in no inventory.
- EA's own `Inventory.TryToMove` does the move in the safe order: remove, add, put back on failure.
- `Stock.Definition.Test` runs `FindAll<Ingredient>` on the Sim's inventory twice (two full copies) for a yes/no answer.

## Fix (lemonstock, ON: logic fix, user rule 12-22)
- Our copy of `Stock.Run`: EA's route, state machine, animations, commodity updates and Tend continuation unchanged. Each ingredient is moved with EA's `TryToMove`. An item the stand cannot take stays with the Sim.
- `Stock.Definition.Test`: EA's `Inventory.Find` with the same test, which stops at the first match. With no ingredient at all EA's own `Test` runs (it sets the "CantStockEmpty" tooltip).
- Object state only, no Sim scope: all households. Player orders: the player's Stock runs the same interaction with the same result, minus the broken state.
- The hooks go in only when the switch is on at load.

## Counters 44200-44204
| Slot | Meaning |
|---|---|
| 44200 | items moved by TryToMove (switch on) |
| 44201 | items left half-removed by EA's `Run` (switch off, measured on the stand after `Run`) |
| 44202 | errors |
| 44203 | items kept by the Sim (stand full: put back) |
| 44204 | `Test` calls answered by the early-exit scan |

## Proof
- Forced repro `lemonstock-force`, queue `force-lemonstock-1222.json`.
- The forced case gives a Sim one stand ingredient (`Ingredient.Create`) and moves it as `Stock` does: EA's two calls (off), the fix's `TryToMove` (on). Target: a Lemonade Stand in the world, else the household's fridge inventory as a stand-in (same `Inventory` code). The item is then removed and destroyed.
- The full `Stock` interaction is not forced; 44200 and 44201 show it in natural play.
- Not yet run in game.
