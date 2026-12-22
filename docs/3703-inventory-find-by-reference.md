# 3703. Inventory.FindItem misses an object left in a stack whose top no longer stacks with it (invfindref, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `invfindref` (tuning `kInvFindRef`), default ON: EA bug fix (hardening).
Source `mods/ts3fixes/src/InvFindRef.cs`, check `Fixes.InvFindRefCheck run|result` (`InvFindRefChecks.cs`).

## The bug

- [verified, decompiled `Sims3GameplaySystems`, `Inventory.FindItem(IGameObject)`, `Inventory.FindItemStack(IGameObject, out
  InventoryStack)`] both skip every stack for which `CanStack(obj, top)` is false (`top.StacksWith(obj)`), then compare by
  reference inside the stacks left.
- Callers: `SetInUse`, `SetNotInUse`, `IsInUse`-style lookups, `GetStackNumber`, `TryToRemove` (via `FindItemStack`).
- An object whose stack key changed while it was stored sits in a stack whose top no longer stacks with it, and is then
  invisible to all of them. The known cause is Identify Seeds (docs/2174, `seedidrestack`): planting then leaves the seed
  behind because `DoPlant` ignores `TryToRemove`'s result.

## Fix

Swaps of both private finders, made only when the switch is on at load. EA's lookup runs first and its answer is kept when
it finds the object; on a miss the stacks are scanned by reference (no `StacksWith` call). An object in the inventory is
always found; one that is not still answers null / 0. No extra cost on a hit; a miss costs one pass over the items.

- Scope: every inventory; no teleport, fake or save change; no player order touched.
- Overlap: complements `seedidrestack` (docs/2174, branch `fix/seedidrestack`, separate switch). That fix re-stacks seeds after
  Identify Seeds (the known cause); this one makes every by-object lookup robust whatever left a stack mixed. Either ships
  alone. No other ts3fixes hook on these methods; simler90 does not patch them.

## Counters

| Slot | Meaning |
|------|---------|
| 35824 | would: EA missed an object the reference scan finds (switch off at runtime) |
| 35825 | fixed: found by the reference scan |
| 35826 | errors (EA's answer kept) |
| 35827 | EA misses checked |

35828-35831 spare.

## Proof status

Forced repro `invfindref-force`, queue `tools/harness/queues/force-invfindref-1222.json`. The agent step `invfindref_force`
gives a household Sim an apple and a tomato (two stacks), moves the tomato's entry into the apple stack (the state Identify
Seeds leaves) and calls EA's `GetStackNumber(tomato)`, off then on. Off must answer 0 with `would` 35824 up; on must answer
the apple stack's number with `fixed` 35825 up; errors 35826 at 0. Undo puts the stacks back. Built from code, not yet run
in game.
