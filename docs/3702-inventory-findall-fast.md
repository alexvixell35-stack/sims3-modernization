# 3702. Inventory.FindAll: k*k in-use scans, and one in-use copy hides the whole stack (invfindallfast / invfindallitem, 2026-12-22)

Status: built from code, NOT RUN in game. Switches `invfindallfast` (tuning `kInvFindAllFast`, perf) and `invfindallitem`
(tuning `kInvFindAllItem`, EA bug fix), both default ON. Source `mods/ts3fixes/src/InvFindAllFast.cs`, check
`Fixes.InvFindAllFastCheck run|result` (`InvFindAllFastChecks.cs`).

## The cost and the bug

- [verified, decompiled `Sims3GameplaySystems`, `Inventory.FindAll<T>(bool, ItemTestFunction, object)`] FindAll hands a
  closure to `ApplyFuncToAllItems`, which calls it for every item of every stack. With `checkInUse` the closure calls
  `GetStackInUse(stack)` for each free item before the `is T` test; `GetStackInUse` does a dictionary lookup and walks the
  whole stack. A stack of k items costs k*k item visits, in every stack of every type: a fridge of 20 stacks of 15 costs
  ~4,500 visits to find a few plates.
- [verified, `FindItem(Type, ...)`, `ContainsType`, `AmountIn<T>`] EA's other finders skip a stack whose top item is not
  the type asked for.
- 252 FindAll call sites, 144 with `checkInUse`; hot ones sit in autonomous Tests (`Fridge_EatLeftovers`, `Bookshelf_Read`,
  `Cane`, `Mailbox+ReturnStolenItem`, Lemonade stand, NectarMaker, FishBowlBase, StockPond, SingerCareer). docs/74 §6.2
  measured `Inventory.FindAll` in 9 of 1,471 managed samples from the cane path alone.
- [verified, `GetStackInUse`] it is true when the stack flag or ANY item of the stack is in use, so one in-use copy hides
  every free copy of its stack from all `checkInUse` callers (sell pickers, Lemonade, ToyBox, PetToyCrate, EatLeftovers).
  EA's per-item finders (`FindItem(Type, ...)`, `ContainsTypeNotInUse`, `FindItemListNotInUse`, `RemoveUpToNumberOfType`)
  test the item plus, where they look at it, the stack flag. Rare in play (in-use windows are short), but real: a picker
  shows nothing while one copy is being carried.

## Fix

One method-body swap of `Inventory.ApplyFuncToAllItems` (non-generic; the generic `FindAll<T>` itself is not swapped), made
when either switch is on at load. When the delegate is FindAll's closure, its captured values (`checkInUse`, test, data,
result list, `T`) are read once and the walk is done in ts3fixes; any other delegate (FindAllOfType, Worth, DestroyItems)
runs EA's body.

- `invfindallfast`: a stack whose top item is not a `T` is skipped (EA's FindItem rule); the stack's in-use state is worked
  out once per stack. Same list type, same stack and item order.
- `invfindallitem`: each item is tested on its own plus the stack's own flag, as EA's per-item finders do.

Result differences (allowed: the game stays the same, the answers are better):
- `invfindallfast`: an item of type `T` in a stack whose top item is not a `T` is not returned. Stacks hold items that
  "stack with" the top, the same class in practice.
- `invfindallitem`: free copies of a stack with one copy in use are returned.

- Scope: every inventory; no teleport, fake or save change; no player order touched.
- Cost: the closure's five fields are read by reflection once per FindAll (a few microseconds), against EA's k*k scans.
- Unbounded worlds: per-call work on one inventory; nothing tied to world size.
- Overlap: NRaas has its own fast FindAll (`Inventories.QuickFind`); this one is written from EA's `FindItem` shape, not from
  it. simler90's core mod only calls FindAll, it does not patch it [verified, search of a local decompile, not committed].

## Counters

| Slot | Meaning |
|------|---------|
| 35816 | would: FindAll walks EA did (both switches off at runtime) |
| 35817 | fixed: FindAll walks done by ts3fixes |
| 35818 | item visits saved (estimate: EA's k*k scans and the items of skipped stacks) |
| 35819 | errors (EA's walk ran instead) |
| 35820 | item would: free copies hidden by a sibling in use (invfindallitem off) |
| 35821 | item fixed: such copies returned |

35822-35823 spare.

## Proof status

Forced repro `invfindallfast-force`, queue `tools/harness/queues/force-invfindallfast-1222.json`. The agent step
`invfindall_force` puts 12 apples into one stack of a household Sim's inventory, marks one in use with EA's `SetInUse`
and calls EA's `FindAll<Ingredient>(checkInUse: true)` with a test that accepts only those 12, both switches off then on.
Off must find 0 of the 11 free apples (`would` 35816, `item would` 35820 up); on must find 11 (`fixed` 35817, `item fixed`
35821 up); errors 35819 at 0. Built from code, not yet run in game.
