# 2112. Store cooking objects call everyone on the lot to the meal (storecalltomeal, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `storecalltomeal` (tuning `kStoreCallToMeal`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/CallToMealStore.cs`, check
`Fixes.StoreCallToMealCheck run|result` (`CallToMealStoreChecks.cs`). Counters 27400-27403.

## What EA's code does

- [verified, decompiled `Sims3.Store.Objects.TeppanyakiGrill`, `WoodFireOven`, `DeepFryerVegas`] when a group meal is
  done, each of the three store objects pushes `ServingContainerGroup.CallToMeal` on the cook with its own definition:
  the Sim list is `Lot.GetAllActors()` (every human and every pet on the lot), the menu text is empty. The grill and the
  oven take the cook out of the list first. The fryer does not.
- [verified, decompiled `ServingContainerGroup.CallToMeal.Run`] `Run` queues a Grab A Serving (player priority,
  `InteractionQueue.AddNext`) on every Sim of the list, and one more on the cook unless the cook is a butler. `AddNext`
  has no duplicate check, and Grab A Serving's own test has no service or greeting check.
- [verified, same file] EA's own lists, the Call To Meal menu entries and `GetCallToMealInteractionForEveryone` (the
  butler's call), only take humans (`Lot.GetSims()`) who are in the cook's household, or have a household, are greeted
  on a residential lot and are not a service Sim. Both also leave out non-playable ghosts and imaginary friends who
  cannot socialise with the cook.
- [verified, whole decompiled tree] four callers build a `CallToMeal.Definition` with an empty menu text: the three
  store objects and `WeddingCake` (the cake cut calls the lot's humans; it is EA's base game list and is left alone).
  Every other definition carries a menu text.

In play: after a teppanyaki, wood fire oven or deep fryer group meal the maid, the repair technician, the mail carrier,
ungreeted walk-bys and, on a community lot, every Sim there drop what they do to take a plate, so the servings go to
them. The fryer cook queues two servings. Pets are pushed too; their push fails its test and has no effect.

## Fix

A swap of `ServingContainerGroup.CallToMeal.Run` (method-body swap with an original stub), installed only when the
switch is on at load. Before EA's `Run`: when the definition has the empty menu text and the dish is not a wedding cake,
the hook asks EA's `GetCallToMealInteractionForEveryone(cook, dish)` for EA's own list and keeps only the Sims of the
store list that are in it (the store list's order kept, nobody added). EA's `Run` then does the rest. The cook is never
in EA's list, so the fryer cook gets the one serving `Run` queues for the cook.

- No EA tuning value changes. The rule is EA's own method, read at use.
- EA's own callers pass a menu text and are not touched. A call whose list is already inside EA's list is not touched.
- It applies to every cook, household or NPC: who is called to a meal is not a route, teleport, fake or save change.
  Household Sims on the lot are always in EA's list.
- No player order is blocked: the player can still send any Sim to the dish, and Call To Meal from the dish's menu is
  EA's own entry.
- [inferred] On a community lot EA's list holds the cook's household only (EA's own Call To Meal > Everyone does the
  same there). So Sims of other households on a community lot are no longer called by the store objects. They can still
  take a serving on their own.
- With the runtime switch off after load the hook only counts the case and keeps the store list.

## Counters

| slot | meaning |
|---|---|
| 27400 | would: a store call that holds Sims EA's list leaves out, runtime switch off (the store list kept) |
| 27401 | store calls trimmed |
| 27402 | Sims taken out of those calls (the cook, service Sims, ungreeted Sims, pets, ...) |
| 27403 | errors |

## Forced repro

`storecalltomeal-force` (tools/harness/repros.json), queue `tools/harness/queues/force-storecalltomeal-1222.json`,
agent step `storecalltomeal_force` (`ForceStoreCallToMealHandlers.cs`). The step builds the fryer's call itself, so the
store objects need not be installed: a group serving made with EA's `Recipe.CreateFinishedFood` next to the active Sim,
a `CallToMeal.Definition` with every actor on the lot (the cook included) and an empty menu text, run with EA's
`InteractionInstance.RunInteractionWithoutCleanup` (the call EA's `ImmediateInteractionTask` makes). It then counts the
queued Grab A Serving entries and cancels them in the same step.

- off arm (runtime switch off): `verdict: BROKEN`, the cook has two entries, would 27400 goes up.
- on arm: `verdict: FIXED`, the cook has one entry, nobody outside EA's list has one, fixed 27401 goes up.
- errors 27403 stay 0. The queue also requires the `settings on` line to name `kStoreCallToMeal`.

Not covered by the repro: the real store objects (they must be installed), and a maid or ungreeted Sim on the lot (the
step counts them when they are there, but does not place them).

## Overlap

- simler90's core mod replaces `GetCallToMealInteractionForEveryone` (docs/data/mod-method-diff.csv; content not read).
  The hook calls whichever version is loaded, so the store meal follows the same list as the butler's call there.
  Nothing known patches `CallToMeal.Run` or the store callers.
- No other ts3fixes switch swaps `CallToMeal.Run`.

## Larger worlds

The hook reads one lot's Sim list per store meal; nothing scales with the world.
