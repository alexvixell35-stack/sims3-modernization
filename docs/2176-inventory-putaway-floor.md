# 2176: invputdownfloor, a refused interaction-end inventory put-away falls back to EA's floor put-down

Status (2026-12-19): static + decompiled (ilspycmd confirmed), built and self-tested offline, **not run in game**. Default off.

## The EA bug

`InteractionQueue.PutDownCarriedObjects` runs at every interaction end. When the interaction left an object in the Sim's hand
and the Sim still has a carry machine, EA picks one hidden put-away (MustRun, ESRB) in this order:

1. `ICustomCarryable`: the object's own `PutDownHeldObject`;
2. an `ItemComp` object, not spoilable, owned by the Sim's home lot or with the Sim at home: `PutInInventory`;
3. any other `ICarryable`: `CarrySystem.PutDownHeldObject` (put down on a surface or the floor).

Each gets `PutDownFailed.Callback` as its failure callback, which only throws
"... left an object in the Sim's hand: X. Attempting to put down that object failed: Put In Inventory" while the object is
still parented to the Sim. Branch 2 fails whenever the put-away is refused: `PutInInventory`'s test (`SimIsInOwnerHousehold`,
inventory parent, `INonMovableToInventoryWhileInUse`, pick-up allowed) fails inside `AddNext`, or its run fails
(`CarrySystem.PutInSimInventory` returns false when `Inventory.CanAdd` refuses). EA never tries branch 3 for these objects
although it is the put-down EA uses for every other carryable. The object stays in the hand with the carry machine, and every
later interaction end queues the same `PutInInventory` again: one script error per interaction end until a reset.

Seen once in a natural-save run (docs/251, 2026-11-12): a household Sim on Baseline-BP loaded holding a book with
a carry machine; cancelling her BedSleep made EA queue `PutInInventory`, which failed and threw from `PutDownFailed.Callback`.

## The fix (switch `invputdownfloor`, default off)

Hook on `InteractionQueue+PutDownFailed.Callback` (not on `PutDownCarriedObjects`, which `bookhand`'s hook already swaps).
When the failed put-away was EA's `PutInInventory`, the object is an `ICarryable` still in a live human Sim's right hand, the
Sim has a carry machine and the put-away was not cancelled, it queues EA's own `CarrySystem.PutDownHeldObject` exactly as
branch 3 does (inherited priority raised to ESRB, MustRun, hidden), with the same `PutDownFailed` as its failure callback,
in the put-away's group so the put-away's own end does not queue another `PutInInventory` ahead of it. If the floor put-down
fails too, EA's callback throws as before (now naming the put-down). Any other case runs EA's callback untouched.
No saved data changes, so there is no `hh` switch.

Counters (fixes-11360): [11360] floor put-downs queued, [11361] seen with the switch off, [11362] errors (EA's callback ran).

## Overlap

- `bookhand` (docs/251) covers a book left in the hand with **no** carry machine; this fix needs one. No shared hook.
- simler90's ilpatch b90 (duel wand put away) edits `PutDownCarriedObjects` for magic wands only. This fix does not touch that
  method and copies nothing from it; with both on, a wand b90 finishes never reaches the callback.

## Sibling (not built)

`CarrySystem.PutInSimInventory` / `CarryUtils.PutInSimInventory` with no carry machine ignore a refused `TryToAdd` and return
true (object left in the hand, later "no carry state machine" error). Not built: no case in normal play was found where a Sim
inventory refuses an object a Sim holds without a carry machine (books are covered by `bookhand`).

## Proof

`node tools/selftest/invputdownfloor/run.ts` (EA model: an error at every interaction end with the switch off; one floor
put-down and no error with it on; a refused floor put-down reaches EA's error once, no loop). Needs an in-game repro: a Sim at
home whose interaction ends with an `ICarryable` that `PutInInventory` refuses.
