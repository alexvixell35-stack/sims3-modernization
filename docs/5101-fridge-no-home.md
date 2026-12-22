# 5101. Household fridge inventory with no home lot (fridgemultnohome)

2026-12-22. Built from code; offline checks pass; not yet run in game.

## Bug [verified, decompiled SharedFridgeInventory, Household, Lot, PreparedFood]
- Every household gets a fridge inventory in `Household.Init`. Its `mFridgeSpoilageMultiplier` is 0 until `UpdateFridgeSpoilageMultiplier` runs.
- `UpdateFridgeSpoilageMultiplier` returns at once when `OwnerHousehold.LotHome` is null. `Lot.MoveOut` calls it right after `SetLot(null)`, so a household that moves out keeps its food and its old multiplier, and a never-housed household keeps 0.
- `InventoryEventCallback` (first spoiled plate added, last spoiled plate removed) and `FoodSpoiledCallback` (`PreparedFood.ForceSpoil` of a plate in the fridge inventory) call `OwnerHousehold.LotHome.GetObjects<IFridge>()` with no null check (`RemoveSpoiledFood` has one).
- With no home lot they throw. The spoil alarm of every plate left in a moved-out household's fridge inventory throws at its first stage, and again at each later stage (`ForceSpoil` re-arms before the callback). The plate never reaches `SpoiledFood`, so "Clean Out Bad Food" misses it after the household moves in again.
- With the multiplier still 0, a plate put in the inventory (`Lot.GetSharedFridgeInventory` hands a selectable Sim its household's inventory on a lot it owns) gets `UpdateSpoilageTime(true, 0)`: alarm at 0 h, spoiled on the next tick. Taking it out divides by 0.
- EA's unused `CleanupFridgeRecipeCaches` re-derives inventories whose multiplier is 0 or 1, so EA knew the 0 case.

## Fix (fridgemultnohome, ON: crash fix, user rule 12-22)
- Only when the household has no home lot. With a home lot EA's three methods run unchanged.
- The fridges come from the lot of the fridge in use: the opened fridge (`CurrOpenedFridge`, else `LastOpenedFridge`), else the plate's own lot (never the world lot).
- The multiplier comes from EA's own rule over those fridges: highest value, -1 ("never spoils") wins, no fridge gives 1. A 0 multiplier is derived before it is used. With no lot known and a non-zero multiplier EA's last value is kept.
- Stink VFX starts and stops on those fridges as EA does on the home lot's.
- Object data only: all households. The hooks go in only when the switch is on at load.

## Counters 44210-44213
| Slot | Meaning |
|---|---|
| 44210 | calls guarded or given a derived multiplier with no home lot (switch on) |
| 44211 | calls that throw or use a 0 multiplier (switch off) |
| 44212 | errors |
| 44213 | multipliers derived from a fallback lot |

## Proof
- Forced repro `fridgemultnohome-force`, queue `force-fridgemultnohome-1222.json`.
- A household with no home lot and no spoiled food (townie or service household):
  - `FoodSpoiledCallback`, as a spoil alarm calls it: EA throws;
  - `UpdateFridgeSpoilageMultiplier` with a fridge in the world as the opened fridge and the multiplier at 0: EA leaves 0, the fix derives it.
- The multiplier and the opened-fridge fields are put back.
- Not yet run in game.
