# 5104. Daily value change for the family inventory (famappreciate, default OFF)

2026-12-22. Built from code; offline checks pass; not yet run in game. Default OFF by user decision (performance; economy unchanged).

## What EA does [verified, decompiled GameObject, Inventory, NectarRack, Terrarium, MinorPet, Ingredient]
- `InitAppreciationDepreciation` sets a global midnight alarm. `AppreciationDepreciationCallback` (private static) works only for the active household with a home lot:
  - every object on the home lot (`AppreciateDepreciateDailyUpdate`);
  - each household Sim's own inventory (`Inventory.AppreciateDepreciateInventoryItems`).
- `NectarRack` is the only object that passes the update on to its own inventory. `Terrarium`, `MinorPet` and `Ingredient` have empty overrides (frozen on purpose).
- The family inventory is never visited. Paintings, sculptures, nectar, relics, gems and alchemy items change value in a Sim's pocket but not in the family inventory.

## Is the skip EA's intent? [inferred]
- For an omission: EA wrote a general inventory helper and called it on Sim inventories and the nectar rack (storage aging where wanted); per-type freezes are explicit empty overrides; nothing marks the family inventory as excluded.
- Against: the callback skips everything off the home lot as well, so EA may have limited the pass on purpose (cost, or keeping stored items stable).
- No code settles it. Treated as balance-visible: OFF by user decision.

## Change (famappreciate, OFF)
- After EA's pass, the active household's family inventory gets the same EA call (`AppreciateDepreciateInventoryItems`), under EA's own conditions (active Sim with a home lot).
- Per-item rules and tuning are EA's. Bookshelves, toy boxes, display cases and other object inventories stay as EA left them.
- The hook goes in only when the switch is on at load.

## Counters 44240-44243
| Slot | Meaning |
|---|---|
| 44240 | daily passes that updated the family inventory |
| 44241 | passes that skipped it (hook in, switch off at run time) |
| 44242 | errors |
| 44243 | family-inventory items updated |

## Proof
- Forced repro `famappreciate-force`, queue `force-famappreciate-1222.json`; the job uses a ts3fixes package built with `--on famappreciate`.
- The forced case runs only the family-inventory part of one daily pass (EA's whole pass would depreciate the lot an extra day): off = skipped, on = EA's call on the family inventory; one item's value is read before and after.
- Not yet run in game.
