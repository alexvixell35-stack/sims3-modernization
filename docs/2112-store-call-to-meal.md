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
  store objects and `WeddingCake` (the cake cut calls the lot's humans; storecalltomeal leaves it alone, the sibling switch
  `weddingcakecall` below handles it).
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

## Siblings (2026-12-22, sib2-1222): store food shouts and the wedding cake

Status: built from code, NOT RUN in game. Two more switches, both default ON because they restore EA's intended behavior
with EA's own rule. Counters 29600-29607 (block `fixes-29600`).

### Store food shouts (`storefoodshout`, tuning `kStoreFoodShout`, `StoreFoodShout.cs`)

- [verified, decompiled `Sims3.Store.Objects.IceCreamMaker.IceCreamMadeCallback`] when a batch is done, every actor of the
  lot (`Lot.GetAllActors`, pets included) but the cook whose Hunger is below `kMaxHungerForShout` gets a High priority
  `GetIceCream` pushed with `InteractionQueue.AddNext`.
- [verified, decompiled `ChocolateFountain.ChangeChocolate.Run`] after a refill the same is done with `HaveSome`.
- [verified, decompiled `InteractionQueue.AddInteraction` / `InsertInteraction`] the only test on the way into the queue is
  the dish's own `Definition.Test` (charred, servings, flavor, human, autonomous vampire); a High priority entry also drops
  the Sim's lower priority entries (`RemoveLowerPriorityInteractions`).
- In play: service Sims, ungreeted walk-bys, Sims of other households and, on a community lot, every hungry Sim there
  drop what they do and take the servings. Pets fail the tuning test, as with the meals.

Fix: swaps of `GetIceCream.Definition.Test` and `HaveSome.Definition.Test` answer false for a shout push to a Sim outside
EA's Call To Meal rule (the rule of `GetCallToMealInteractionForEveryone`: a human of the cook's household, or a Sim with a
household who is greeted on a residential lot and is not a service Sim; never a non-playable ghost or a Sim the cook
cannot socialise with). `InsertInteraction` then takes its own failure path and the Sim's queue is untouched. A Test is a
shout push only inside the shout: the ice cream callback is bracketed by a swap of `IceCreamMadeCallback` (a scope keyed
by the running task, the maker and its cook); the fountain shout is recognised as the refilling Sim's own task while its
current interaction is `ChangeChocolate` on that fountain (no swap of that yielding `Run`). Every other call of the two
Tests (pie menu, autonomy, the queued entry when it starts, the cook's own push) is EA's. No player order is touched;
the shout is autonomous.

| slot | meaning |
|---|---|
| 29600 | would: a shout push the rule leaves out, runtime switch off (EA's push kept) |
| 29601 | shout pushes refused |
| 29602 | shout pushes kept (inside the rule) |
| 29603 | errors |

Forced repro `storefoodshout-force`, queue `tools/harness/queues/force-storefoodshout-1222.json`, agent step
`storefoodshout_force` (`ForceStoreFoodShoutHandlers.cs`). The store objects are not in the repro saves, so the step calls
`Fixes.StoreFoodShoutProbe`: the swapped `Definition.Test` run on bare `IceCreamMaker` / `ChocolateFountain`
instances (filled with servings and a flavor, as EA fills them before the shout: both Tests refuse an empty dish) inside a shout scope for the active Sim's lot. Outsider: a human of another household not greeted there;
insider: another member of the cook's household. Off arm `verdict: BROKEN` (outsider let through, would 29600 +2); on arm
`verdict: FIXED` (outsider refused on both dishes, fixed 29601 +2, insider never refused); errors 0. Not covered: the real
callback scope and the fountain's task test (they need the store objects placed).

### Wedding cake (`weddingcakecall`, tuning `kWeddingCakeCall`, `CallToMealStore.cs`)

- [verified, decompiled `WeddingCake`'s partner join `Run`] the cake cut builds `CallToMeal.Definition` from
  `Lot.GetSims()` minus the couple and Sims taking home video, empty menu text, High priority. `CallToMeal.Run` queues a
  player-priority Grab A Serving on each.
- In play: the caterer, bartender, maid, paparazzi and ungreeted walk-bys queue for cake.

Fix: the storecalltomeal hook on `CallToMeal.Run` (installed when either switch is on at load) keeps, of the cake's list,
the Sims in EA's `GetCallToMealInteractionForEveryone(cutter, cake)` list plus the host and guests of a party on the
cake's lot (EA's `Party.GetIsGuestOrHostAtAParty`, its `Host` and `Guests`). Party guests stay even on a community lot,
where EA's list holds the household only. Nobody is added.

| slot | meaning |
|---|---|
| 29604 | would: a cake call with Sims outside EA's list and the party, runtime switch off (the cake's list kept) |
| 29605 | cake calls trimmed |
| 29606 | Sims taken out of those calls |
| 29607 | errors |

Forced repro `weddingcakecall-force`, queue `tools/harness/queues/force-weddingcakecall-1222.json`: the
`storecalltomeal_force` step with `cake: true` makes a buy-catalog `WeddingCake` next to the active Sim and runs the cake
cut's call shape with every actor, the cook included (the cook is outside EA's list and no guest, so it is always taken
out). Off `verdict: BROKEN` (cook 2 entries, would 29604), on `verdict: FIXED` (cook 1 entry, fixed 29605), errors 0.

### Not built (lead "also in these files")

- The "Serious Home Chefs" lifetime-happiness bonus goes to every actor of the lot, with the `item != null` test after
  use (IceCreamMaker, DeepFryerVegas). Not built: who should get the bonus is not shown by EA's code, and the
  late null test was not traced to a real null (not proven).
- `WoodFireOven.AddCookingBuffs` buffs pets and NPCs: not built, EA's intent there is unclear.

### Overlap

Nothing known patches `IceCreamMadeCallback` or the two dish Tests. simler90's replacement of
`GetCallToMealInteractionForEveryone` (see above) also decides the wedding cake list.

