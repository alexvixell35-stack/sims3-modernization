# 4103: high chair bowl: null cleanup, orphan bowl, late check (highchairbowl, highchairbowlfirst)

Status: built from code 2026-12-22, **not yet run in game**. Switches `highchairbowl` and `highchairbowlfirst` (tunings `kHighChairBowl`, `kHighChairBowlFirst`), both **default ON**. Counters 38230-38235 (block 38230-38239, `kCounterSlots` 38260). Forced repro `highchairbowl-force`, queue `tools/harness/queues/force-highchairbowl-1222.json`.

## 1. EA code [verified, decompiled HighChairBase]

- **Null bowl at cleanup.** `ToddlerEatFood.Cleanup` calls `DestroyBowlCallback`, which reads `Target.FoodBowl.IsActorUsingMe(Actor)` with no null check. (The bottle twin, `CleanupBabyBottle`, does check.) `HighChairBase.DoReset` destroys the bowl and sets `FoodBowl = null` *before* `base.DoReset` resets the chair's users. The toddler's queue reset then runs `ToddlerEatFood.Cleanup` on the null bowl, which throws a `NullReferenceException` inside the reset, and the rest of that cleanup is skipped.
- **Orphan bowl.** `GiveBabyFood.Run` and `ServeHeldFood.Run` set `Target.FoodBowl` first and only later queue `ToddlerEatFood` on the toddler (`AddNext`, with the result unused). If the add fails, or the feeder is reset or throws in between, nothing ever destroys the bowl. While it stays, `GiveBabyFood`, `GiveBottle` and `ServeFood` refuse the chair (`FoodBowl != null`) until the chair itself is reset.
- **Late check.** Both Runs test "the chair already has a bowl" only after `RouteToSlot` and `ChildUtils.StartObjectInteractionWithChild`, then return false. The Definition's Test makes the same check at queue time, so this matters only when a second feeder was queued before the first one's bowl appeared.

## 2. Fix

- `highchairbowl`:
  - `DestroyBowlCallback` returns at once when `FoodBowl` is null.
  - When either Run ends, on any path including a reset, it checks for an orphan. It releases the bowl with EA's own release (`FoodBowl = null`, `RemoveFromUseList`, `Destroy`), as `DestroyBowlCallback` does, when all of these hold:
    - there was no bowl at the start of the Run;
    - a bowl is there now;
    - no other adult is on the chair's use list;
    - no `ToddlerEatFood` for this chair is in the toddler's queue.
- `highchairbowlfirst`: the bowl check moves before the route. The result is the same, without the wasted walk or the cancelled placeholder on the toddler.

Not a save change beyond EA's own release, and not a teleport. It applies to every Sim (docs/1024). Hooks go in only when the switch is on at load. With a runtime switch off they count the would-fix case (38233, 38234) and keep EA's result.

## 3. Forced repro

`highchairbowl-force` buys a high chair (class match). The force step:
1. Calls EA's `DestroyBowlCallback` through reflection on a fresh `ToddlerEatFood` for the empty chair, which is the state the reset leaves.
   - Off: `NullReferenceException`, would 38233 rises.
   - On: no throw, fixed 38230 rises.
2. Only with `highchairbowlfirst` on (EA's Run would route from the agent call), puts a bowl on the chair and runs `GiveBabyFood.Run`. It must return false at once, and fixed 38232 rises.

The orphan release has no forced path, because it needs the feeder reset between `FoodBowl = bowl` and the `AddNext`. Its decision rows are in `HighChairBowlCheck run`.

## 4. Siblings

- `GiveBottle` / `ToddlerDrinkBottle` have the same order. Their cleanup already null-checks; the orphan bottle case is not handled here (a lead).
- `ServeFood` (the adult carries a plate to the chair) ends in `ServeHeldFood`, which is covered.
