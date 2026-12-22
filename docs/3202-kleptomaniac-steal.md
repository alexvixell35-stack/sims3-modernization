# 3202: Kleptomaniac steal fixes (kleptonpcswipe, kleptostealpick, kleptostealnull)

2026-12-22. Decompiled code only. Built, NOT RUN in game. All three switches default ON. Counters 32824-32831 (block
`fixes-32824`). Code: `mods/ts3fixes/src/KleptoSteal.cs`, check `KleptoStealChecks.cs`, agent step
`kleptosteal_force` (`ForceKleptoStealHandlers.cs`), repro `kleptosteal-force`, queue
`tools/harness/queues/force-kleptosteal-1222.json`.

## 1. kleptonpcswipe: the autonomous swipe ad is dead for NPCs

- `SwipeSomethingAutonomous` (an immediate `Lot` interaction the Kleptomaniac trait advertises) has a `Definition.Test`
  with hour, room and object checks but no selectable test [verified].
- Its `Run` builds a `TraitFunctions.SwipeSomething` instance and pushes it. `SwipeSomething.Definition.Test` returns
  `GenericFail` when `!sim.IsSelectable` [verified], and `InteractionQueue.AddInteraction` calls `entry.Test()` and
  drops the entry when it fails [verified].
- So for every NPC Kleptomaniac the ad can win an autonomy pass and nothing happens: the pass is lost, and the next
  pass may pick the same ad again.

**Fix:** the autonomous test returns false for non-selectable Kleptomaniacs, before EA's object query. This is
SwipeSomething's own rule moved to where autonomy sees it. Selectable Sims run EA's test unchanged. No tuning or
player order is touched; NPCs simply pick their next-best ad instead of a no-op.

## 2. kleptostealpick: O(n^2) steal pick at work and school

`TraitKleptomaniacStealItemFromWork` and `...FromSchool` (once per Kleptomaniac per work or school day end, after
EA's chance roll) build the product list of two catalog filters and loop: pick a random element, `List.Remove` it
(an O(n) search and shift), and keep it if it passes the price cap, `ShowInCatalog` and `IsStealable` [verified].
With a low cap (school, low career levels) and every pack's catalog most draws fail, so the loop costs close to
n^2/2 element compares plus the native property reads [inferred; the repro times it].

**Fix:** the same two lists, the same rule per product (cap only with an occupation at work, as in EA), and a
uniform draw without replacement done by swapping the drawn item to the end of the live part (O(1) per try). EA's own
`AddToInventory` then runs with the chosen product. The draw is the same distribution as EA's; only the random
sequence differs. An error falls back to EA's body (counter 32829).

## 3. kleptostealnull: null object after a failed create

When `CreateObjectOutOfWorld` throws, EA's own catch in `TraitFunctions.AddToInventory` sets the object to null, then the
code calls `TryToAdd(null)` and `null.Destroy()`: a NullReferenceException out of the career or school day-end code
[verified]. **Fix:** EA's body runs inside a wrapper that ends a NullReferenceException when a product was chosen and the
family inventory exists. The object was never made, and the rest of EA's body only acts on a non-null object, so
nothing is skipped. Any other NullReferenceException is rethrown.

There is no safe way to force a failing native create (a bogus product handle reaches native code), so the repro is a
pure check: `KleptoStealCheck("null")` runs the same wrapper (`KnlRun`) around a body that throws the exception.

## Not built

- **CrystalBall.cs:525** has the same `Remove` loop shape; it runs once per use on a short list, so it is not worth a
  swap.

## 4. Switches and counters

| switch | tuning | default | counters |
|---|---|---|---|
| `kleptonpcswipe` | `kKleptoNpcSwipe` | ON (bug fix) | 32824 would (off), 32825 refused, 32826 errors |
| `kleptostealpick` | `kKleptoStealPick` | ON (performance) | 32827 drawn by the rewrite, 32828 would (off), 32829 errors |
| `kleptostealnull` | `kKleptoStealNull` | ON (crash guard) | 32830 caught, 32831 would (off: rethrown) |

Each hook goes in only when its switch is on at load; with the runtime switch off it runs EA's path and counts would.

## 5. Proof plan

Forced repro `kleptosteal-force`: op `npc` asks the autonomous swipe test for an NPC Kleptomaniac (one that takes the
trait for the call if none exists); op `steal` runs the school steal on the active Sim, timed, and destroys what it
added. Off arm: both `verdict: BROKEN` (would counters). On arm: both `verdict: FIXED` (test False and refused +1;
drawn +1). The null check: off `rethrown ... BROKEN`, on `ended ... FIXED`. Errors 0. Not run in game yet.
