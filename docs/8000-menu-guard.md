# 8000. Menu guard, and the special seeds that stop the fridge (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/MenuGuard.cs`, checks in `MenuGuardChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Player reports (not reproduced): "There's an issue with some special seeds kept in sim's inventory, which makes that sim unable to click on the fridge", and three more in a forum thread of 2022 to 2025 [community]: no menu at all with that one Sim, other Sims fine, the Sim's own autonomy fine, resets do not help, taking the "special seeds" out does (53 of them in one case), "many objects" affected. `menuguard` is a guard and a diagnostic, not the fix of a known cause.

## What the reading of the click path showed

- `PickObjectTask.ProcessClick` -> `OnPick` -> `GetAllInteractionsForActor` -> `ValidateInteractionList` -> `PieMenu.TestAndBringUpPieMenu`. `UiMouseClickProcessorTask.Simulate` has a `finally` but no `catch`: an exception ends the click in silence. So the symptom fits an exception.
- Autonomy does not take this path: it tests the fridge's own entry and never calls its `AddInteractions`, where the meals are listed.
- The name shown for the seeds is "Unknown Special Seed" (read from the game's English text). The special plants are Life, Flame, Vampire (Plasma Fruit), Egg, Cheese, Burger and Steak Plant (`Ingredient`), and Death Flower Bush, Money Tree, Omni Plant and Forbidden Fruit (`PlantableNonIngredient`). Unknown seeds of one rarity share a stack across these classes.
- Of the fridge's own entries only the meals, the pet food entry and the genie lamp entry read the inventory. The meal scan takes three free items of each stack that starts with an `Ingredient` which is no seed; `PlantHelper.IsSeed` skips every seed with a plant part and reads no rarity, quality or name.
- The nine entries every object gets from the Sim (`AddSelfObjectInteractions`) read no seed either.
- `IsIngredientMeOrAChildOfMe` answers no for an item without data and for an empty entry. A destroyed seed that is still listed counts as produce: wrong, but no exception.
- A stack whose list is null or empty throws at `List[0]`. All ways to add, remove, load and drag items were read; none leaves such a stack.
- The tables of the game have no doubled key, no plant without a record and no missing parent (78 ingredients, 63 plants).
- Store plants: one table each for ingredients and plants (`Ingredients_store`, `Plants_store`). When a Store set is added while the game runs, the first row that is already loaded throws and the rest is not read. No Store content is installed on the machine used, so the set "Bohemian Garden" could not be read. A missing record leaves a seed without data or without plant; on this path both are tested for.
- A mod can still be the cause: one that puts its own entries on kitchen objects runs its own code in this menu. The log line names the entry's class.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `menuguard` | on | 68000 / 68001 / 68002 | one entry or item that throws no longer takes a whole object menu down |
| `mixedstackfind` | on | 68003 / 68004 / 68005 | a search in an inventory looks at the type of every item, not only of the first one in a stack |

68006-68019 are spare.

## menuguard

- Cause: no step of the menu build has a try: one entry, or one bad item in the ingredient scan, that throws ends the click, and no menu opens.
- When: A click runs GetAllInteractionsForActor, BuildInteractions, ValidateInteractionList and PieMenu.TestAndBringUpPieMenu. The meals of a fridge read every stack of the inventory first, and a stack without items throws there.
- Fix: EA's method runs first and its answer goes on unchanged, so a healthy menu is the same menu. Only when it threw is the same work done again entry by entry (item by item in the ingredient scan), and what throws is left out. Eight hooks: `GetAllInteractionsForActor`, both `BuildInteractions`, `ValidateInteractionList`, `PieMenu.TestAndBringUpPieMenu`, `Inventory.GetCookableIngredients` `Recipe.CalculateCost`, and `PickObjectTask.ProcessClick`, which only logs. A recipe that cannot be priced at all gets EA's own answer for a dish that cannot be made. `ResetException` always goes on (the game's mscorlib has no `ThreadAbortException` type; one from outside is matched by name). No item is changed or removed. Each kind of failure is logged once, at most 40 kinds per session. Cost without a failure: one extra call and a try per menu step.

## mixedstackfind

- Cause: Inventory.FindItem, FindItemListNotInUse and ContainsType test the type of the first item of a stack only, and give every item of it to the test function.
- When: Unknown seeds of one rarity stack together (PlantHelper.ShouldStack). An "Unknown Special Seed" stack holds Life Fruit, Flame Fruit and Plasma Fruit, which are Ingredient, next to Money Tree and Death Flower, which are not. MakeGourmetFoodForPet.IsHorseFood then reads a null, each time a Sim of a household with horses weighs that entry of the fridge. FindAll tests each item.
- Fix: EA's search runs first. When it threw, or found an item of another type, it runs once more with the type test on each item, as `FindAll` has it. Any other answer goes on unchanged. The generic `AmountIn<T>` has the same shape; a generic method cannot be hooked, and none of its test functions reads the item without a check.

## Overlap

- `invfindref` hooks the two searches by object, `invfindallfast` the walker of `FindAll`; the three hooked here are the searches by type. They stack.
- `piecachefacts` (#1556, open) and `socialtestmemo` (open) hook `GameObject.OnPick`, one level above; the scope they open closes in a `finally`. They stack.
- `canmakefacts` and `cleanupwasher` (#1628, open) hook `Food.CanMake` and a dishwasher test, called by the entries guarded here. They stack.
- `seedidrestack` (#1400) and `invfindref` (#1489) repair mixed seed stacks; this switch does not touch the inventory.
- simler90's core mod (version 242): the hooked methods are in it with the same signatures; the build's reference check runs against it. Its own code runs first, as EA's does.

## Looked at and left alone

- A guard inside `AddFoodPrepInteractions` per recipe: the method is in a generic class, one body per object type. The scan and the price are guarded instead, and entries made before a failure stay.
- Tooltips of greyed entries are asked for when the mouse is on them, after the menu is open: not guarded.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

## The probe

`seedfridgeprobe` (agent step `seedfridge_probe`, queue `force-seedfridgeprobe-1222`) empties the active Sim's inventory, turns
both switches off and then tries, in this order:

1. The reported case: 1, 2, 20 and 53 unknown special seeds (quality and secrecy from a seed spawner of the world), in one stack
   and in stacks of five, and 53 identified in place. The click is EA's own `OnPick`; the menu of one object of every class on the
   home lot is built as well.
2. Controls made by hand: an empty stack (it must stop the menu, else the answer is HOLLOW), one without a list, one without an object.
3. Every ingredient and every other plantable object of the game: seed and produce, known and unknown, one and five less two, seeds in
   three qualities (also `Quality.Any`), mixed stacks per rarity (as found, identified in place, one planted after that). The Science
   Lab, the mailbox and the treasure spawners make their seeds from the same two lists. Store and mod kinds come last and are counted.
4. Seeds with broken records made by hand: plant missing, record missing, doubled, unknown key, no plant part.

For each it builds the menus of the fridge, stove, grill, microwave, food processor, counter, planter and science station and
compares them with the empty inventory. A menu that takes over a second is reported too. The findings name the kind, the object, the
exception and the first stack lines.
