# 2099. Consigned items come home from a trip with no interactions (`consignreturnhh`)

2026-12-19. Built from code, not yet run in game. Switch `consignreturnhh` (tuning `kConsignReturnHh`), default off.
Counters 10042-10045 (registry `fixes-10042`). Code: `mods/ts3fixes/src/ConsignReturn.cs`, rule `ConsignReturnCore.cs`.

Claim marks: **[verified]** = read in the decompiled game code; **[inferred]** = our reading, not checked in game.

## 1. The bug [verified]

Consigning an item (`OnConsignedItem`) calls `obj.DisableInteractions()`, which adds an `InteractionsDisabledComponent`
with a count of 1. Both normal ways out of the consignment list undo it:
- Cancel Consigned Items (`CancelConsignedItems.PostAnimation`) calls `EnableInteractions()`.
- An unsold item past `kConsignmentLifespan` (the daily alarm) is mailed back and gets `EnableInteractions()`.

The third way out, `OnPreReturnHome` (subscribed to `GameStates.PreReturnHome`, run when the household goes home from a
travel world), moves every item still on consignment into its Sim's inventory (or the family inventory), destroys the items
of Sims it cannot find, and clears the list. It never calls `EnableInteractions()`. The component is a saved object
component, so the item comes home with interactions disabled: every interaction test returns
`Special_InteractionsDisabled` and the item has no menu. It can no longer be used, sold or consigned again.

The same handler, with the same gap, is in all four consignment registers:
`ConsignmentRegister`, `PotionShopConsignmentRegister`, `BotShopRegister` (static lists `sConsignedObjects`) and the store
object `FruitVeggieStand` (instance list `FVShoppingRegister.mConsignedObjects`).

## 2. The fix

Each of the four `OnPreReturnHome` handlers is swapped when the switch is on at load. The hook lists the consigned objects
before EA's handler runs, runs EA's handler as it is, then calls `EnableInteractions()` once on every listed object that
still exists and still has its interactions disabled. That undoes the consign's own disable, as the cancel and expiry paths
do. Objects EA destroyed are left alone. The handler runs once per trip home, so the cost is nil.

Household-visible (items of the active household's Sims), so the switch is the `hh` variant only.
Counters: [10042] items re-enabled, [10043] would (switch off at run time), [10044] errors, [10045] handler runs with items.
Self-check: `node tools/selftest/consignreturn/run.ts`.

## 3. Repro (not run)

Travel to a world with a consignment register (for example the Bot Shop in the future world), consign an item, then go home
before it sells or expires (within `kConsignmentLifespan` days). Off: the item is back in the inventory with no interactions.
On: it has its normal menu, and [10042] counts it.

## 4. Other mods

NRaas Consigner unsubscribes EA's handlers and runs its own (which also does not re-enable the items); with it installed
the swapped EA handlers are not called and this fix does nothing. No NRaas code was used. Not the same as
`consignmentlastday` (`EpBatch2Logic.cs`), which fixes the daily sale roll.
