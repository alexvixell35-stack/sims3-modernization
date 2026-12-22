# 8000. Menu guard, and the seeds that stop the fridge (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/MenuGuard.cs`, checks in `MenuGuardChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Player report (not reproduced): "There's an issue with some special seeds kept in sim's inventory, which makes that sim unable to click on the fridge." This switch is a guard and a diagnostic, not the fix of a known cause.

## What the reading of the click path showed

- Of the fridge's own entries only the meals, the pet food entry and the genie lamp entry read the inventory. The meals are one definition: it takes three free items of each stack that starts with an `Ingredient` which is not a seed, then prices every recipe.
- `PlantHelper.IsSeed` skips every seed that has its plant part, known or unknown, and reads no quality or name. Money Tree, Omni Plant, Death Flower and the other `PlantableNonIngredient` kinds are no `Ingredient` and are skipped too.
- `IsIngredientMeOrAChildOfMe` answers no for an item without data and for an empty entry. A destroyed seed that is still listed counts as produce: wrong, but no exception.
- A stack whose list is null or empty throws at `List[0]`. All ways to add, remove, load and drag items were read; none leaves such a stack.
- So either a mod or an old save makes such a stack, or something else in the menu throws. The guard covers both and logs which.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `menuguard` | on | 68000 / 68001 / 68002 | one entry or item that throws no longer takes a whole object menu down |

68003-68019 are spare.

## menuguard

- Cause: no step of the menu build has a try: one entry, or one bad item in the ingredient scan, that throws ends the click, and no menu opens.
- When: A click runs GetAllInteractionsForActor, BuildInteractions, ValidateInteractionList and PieMenu.TestAndBringUpPieMenu. The meals of a fridge read every stack of the inventory first, and a stack without items throws there.
- Fix: EA's method runs first and its answer goes on unchanged, so a healthy menu is the same menu. Only when it threw is the same work done again entry by entry (item by item in the ingredient scan), and what throws is left out. Seven hooks: `GetAllInteractionsForActor`, both `BuildInteractions`, `ValidateInteractionList`, `PieMenu.TestAndBringUpPieMenu`, `Inventory.GetCookableIngredients` and `Recipe.CalculateCost`. A recipe that cannot be priced at all gets EA's own answer for a dish that cannot be made. `ResetException` always goes on (the game's mscorlib has no `ThreadAbortException` type; one from outside is matched by name). No item is changed or removed. Each kind of failure is logged once, at most 40 kinds per session. Cost without a failure: one extra call and a try per menu step.

## Overlap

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
the guard off and puts in every ingredient and every other plantable object of the installed packs: as a seed and as produce, known
and unknown, one and in a stack of five with two taken out, seeds in three qualities (also `Quality.Any`), mixed stacks per rarity
(as found, identified in place, and with one planted after that), a seed without plant data, an ingredient without data. The
Science Lab, the mailbox and the treasure spawners make their seeds from the same two lists. For each it builds the menus of the
fridge, stove, grill, microwave, food processor, counter, planter and science station as a click does, and compares them with the
empty inventory. An empty stack made by hand must stop the menu, else the answer is HOLLOW. The findings name the kind, the
object, the exception and the first stack lines.
