# 8000. Menu guard, and the special seeds that stop the fridge (2026-12-22)

Status: r22-m5 proved `dragrefused` and `onelist` together in the stress step without identified seeds (off BROKEN, on CLEAN). `emptystack` read BROKEN in its off arm, its on arm has not run. `menuguard` caught a hand-made empty stack in r22-m1; its forced repro stopped in its own step in r22-m7 and is rewritten, NOT RUN since. `mixedstackfind`, `cookscanlive`, `stacksplit` and the present stress step are built from code, NOT RUN. Source `mods/ts3fixes/src/MenuGuard.cs`, `StackGuard.cs`, `InvOneHome.cs`, `StackSplit.cs`, checks in `MenuGuardChecks.cs`. A swap is installed, with an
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
- A stack whose list is null or empty throws at `List[0]`: see "How a stack can become empty".
- The tables of the game have no doubled key, no plant without a record and no missing parent (78 ingredients, 63 plants).
- Store plants: one table each for ingredients and plants (`Ingredients_store`, `Plants_store`). When a Store set is added while the game runs, the first row that is already loaded throws and the rest is not read. No Store content is installed on the machine used, so the set "Bohemian Garden" could not be read. A missing record leaves a seed without data or without plant; on this path both are tested for.
- A mod can still be the cause: one that puts its own entries on kitchen objects runs its own code in this menu. The log line names the entry's class.

## Run r22-m1 (2026-12-22, Bridgeport)

- Fridge, 782 variants: none stopped the menu. 1, 2, 20 and 53 special seeds, unknown or identified: the menu opened each time. The hand-made empty stack stopped it as the players describe (`ArgumentOutOfRangeException` in the ingredient scan, no menu, no message).
- "Sim: 360 of 362 entries": **not from the seeds**. In r22-m3 the same 782 variants lost no entry; in r22-m2 and r22-m2b the missing ones were `SocialInteractionA+Definition` entries, which depend on the moment and on the other Sims. What was noted before that: The home objects were looked at for the seven report variants only (so "no other kind did it" was never tested), all seven had it, and the baseline was a single earlier build. With both switches on it was gone, but for one lone seed the hooks return EA's own answer unless EA throws, and nothing threw. So something other than the seeds or the switches changed the menu after the first build. **Which two entries is not known**: that run kept no names. The probe now builds the baseline twice, names the entries, and builds a short menu again without the seeds.
- "Click on microwave: no menu": never compared with an empty inventory. The log shows EA's "no interactions" tooltip at that moment, so no entry of that object passed its test. The probe now clicks every object once before the seeds.

## Runs r22-m2 and r22-m2b (2026-12-22): broken stacks from ordinary drags

The stress step with random seed 1222 broke stacks in EA's own code, with the first four switches off (r22-m2) and on (r22-m2b) alike:

| State | off | on | What it is |
|---|---|---|---|
| PARENT | operation 7 | operation 7 | an item in the Sim's stack says it belongs to another inventory |
| DOUBLE | 71 | 71 | an item listed twice in one inventory (family) |
| DEAD | 121 (family) | 161 (another Sim) | a destroyed item still listed |
| LOST | - | 161 (family) | living items under a destroyed first item |

No fridge click failed in either run. Read from the code [verified, decompiled], all four have **one** cause:

1. **PARENT.** The drag end of the inventory window (`InventoryPanel.OnItemGridDragEnd`, `ShiftDragHelper`, `OnExpandedItemGridDragEnd`, `BuyController`) does `flag &= TryRemoveStackFromInventory(...)` and then calls `TryInsertNewStackAt` whatever the answer was. `Inventory.TryToRemoveStack` refuses the whole stack when one item is reserved. `AddInternal` lists every item in the target too and overwrites `ItemComp.InventoryParent`. Operation 7 was exactly that: 52 seeds, one reserved, refused, inserted.
2. **DOUBLE.** The same drop again. `TryInsertNewStackAt` asks only whether the *first* item is in the target already, and `AddInternal` looks in the new stack only. A stack that starts with a new seed and goes on with seeds of the first refused drop (operation 71) lists those twice.
3. **DEAD.** A doubled item is sold, given, planted or consigned: `Destroy` takes it out of the one inventory it names. Every other entry stays. The step saw it later than it was made: the game disposes of an object only after the running step, and 121 and 161 are the first operations of a new step (steps ended at 120 and 160).
4. **LOST.** `CanStack` says no to a destroyed first item, so `FindItem` and `FindItemStack` skip the whole stack: its living items can be neither taken out nor reserved nor planted.

EA's load repair keeps the state: `RemoveDeadItems` drops DEAD, but `MakeChildrenParentConsistent` takes a doubled item out and adds it to the same inventory again, for the Sim's inventory and then for the other one. Both lists have it after every load.

Not a fault of EA: the `ArgumentOutOfRangeException` in `RemoveByForce > FindItemStack` at the end of both runs. The step's own cleaning emptied a stack by hand and then destroyed its last item, so EA read the first item of an empty stack. Corrected.

**Can a player get there?** The step made the reservation itself, in the middle of the drag. In play a stack with a reserved item cannot be picked up (`InventoryItemWin.InUse`), so the reservation has to come while the stack hangs on the mouse: a Sim starts a queued action that uses one of these items (`Inventory.SetInUse`: bait for fishing, food for a pet bowl, a gem to cut, scrap for the workbench, a fish to mount) and then the player lets go over the open fridge, a chest or another Sim. That is a narrow window, but ordinary play. **For seeds it is narrower still**: `PlantObject` reserves a seed and at once asks for the place of the soil with the hand tool; while the player holds a stack the tool is taken, the question fails and the seed is free again in the same step. No ordinary action that reserves a *seed* during a drag was found. The family inventory opens in live mode only by EA's debug entry; there the step used the same code for a target a player reaches in Buy Mode only.

**Does it explain the players' report? By the code, no.**

- A click on the fridge reads the Sim's inventory in `GetCookableIngredients` (meals) and `ContainsType(GenieLamp)`. PARENT and DOUBLE change neither: the seeds are living seeds and are skipped. With DEAD or LOST the scan returns the destroyed fruit and nulls; `Recipe.CalculateCost` tests both (`IsIngredientMeOrAChildOfMe`), and a destroyed item still has a type for `ContainsType`. Nothing throws. The entries other objects get read no seed.
- The players took the seeds out by hand. A seed in PARENT or under a dead item cannot be dragged: the window asks `Contains` (the item's own `InventoryParent`) or finds no such item.
- What is left is a mod or Store appliance that reads the dead entries of the scan (see below). The forced repro clicks the fridge in each state to test this answer.

**Another dead click in the same code** [verified, decompiled, NOT RUN]: `InventoryPanel.DoPartialDrop` (a part of a stack: Shift, or a target with little room) stops at the first refused item. It inserts nothing and does not empty the hand. The items taken out before that are in no inventory, and because `SceneMgrWindow` still holds objects, every click in the world goes to the hand tool: no menu, no message, on every object. It fits "as if it was never clicked" and "many objects", but it would hit **every** Sim of the house and ends with the session, which the reports do not say. Not a proven cause. Fixed under `dragrefused`.

**The exception of run r22-m4.** `dragrefused-force` stopped in its off arm with a `NullReferenceException` in `HudModel.GetIsShareableFromObjectGuid`, from `InventoryPanel.RepopulateInventory`. The null is the catalogue product: EA reads `GetProduct(...).IsGiftable` without a test. The first item of the Sim's stack was the seed the step had sold just before, still listed (DEAD) and destroyed in the same step: the script object is still found, its product is not. One step later the object is gone, `ObjectFromId` answers null and EA returns no. In play [read from the code, NOT RUN] the window is not drawn in the step that destroys: a sale runs `Destroy` in a task of its own (`SellBase`), and a change of the inventory only marks the window for its next tick. So no way for a player was found, and with `dragrefused` on the doubled entry is not made. It would not be the dead click either: the hand is empty before the window is drawn, and the window would stay without the stacks from the bad one on, so the player could not take the seeds out. The repro now sells last and draws the window again one step later; "window drawn again: throws" would prove this wrong.

## Run r22-m5 (2026-12-22): identified seeds stay in the wrong stack

Commit 9006340d6, both arms. Random seed 1222 without identified seeds: off BROKEN (PARENT at operation 9), on CLEAN (200 operations, 177 seeds, 10 clicks, nothing found). Random seed 1223 with identified seeds: off BROKEN, on still LOST at operation 8 (2861 times in 400 operations; the verdict of that version did not count it).

**Operation 8** was "all identified" on the Sim's own stack of 13 unknown special seeds. All became known where they lay: "VampireFruit under Lifefruit" (off), "Flame Fruit under VampireFruit" (on). No drag and no reservation is needed. The step wrote the field itself; EA's code does the same in one place only, `GardenStation.IdentifySeeds.DoIdentifySeeds` (Sims 3 **Store** object). Every other writer of `PlayerKnowledgeOfPlantableType` works on seeds that are in no inventory (`Plant`, `CrystalBall`).

What that stack then does [verified, decompiled; `X` = a seed of another plant than the first one]:

| Act | Result |
|---|---|
| inventory window | one stack with the first seed's name and picture and the count of all; `X` shows only in the opened stack |
| search by object (`FindItem`, `FindItemStack`) | not found: no reservation, no stack number, refused removal. Searches by type see it, but by the first item's type (`mixedstackfind`) |
| planting `X` | the plant is made, the seed stays listed and is the plant's own seed object at the same time; when the plant goes, a destroyed entry stays |
| selling `X` from the opened stack | the refused removal is ignored, the money is paid, the seed destroyed, the entry stays: DEAD |
| dragging `X` elsewhere | refused and inserted all the same: PARENT (`dragrefused` stops the insert) |
| dragging or selling the whole stack or its first seed | works |
| save and load | the stack stays mixed; destroyed entries go (`RemoveDeadItems`) |
| a trip | sorted: every item is added again |

**The click, for this case.**

- Fridge, stove, microwave, food processor, game grill: the stack begins with a living seed and is skipped. When a destroyed ingredient seed comes first, the scan hands out it and up to two more, with null for a Money Tree or Death Flower. EA's price test copes. r22-m5: 392 clicks off, 344 on, 169 and 77 of them with the Sim's own inventory broken, 20 with dead entries in the scan, one save and load between: the fridge menu opened each time.
- **The Store's teppanyaki grill and wood-fired oven do not cope** [verified, decompiled, NOT RUN]. Their `AddInteractions` and `Test` call `CanMakeRecipe` > `FindAllIngredients` > `GetIngredients`, which reads `item2.Key` of each entry. On a null that throws while the menu is built: the click ends in silence, for this Sim only, until the seeds are gone or the game is loaded again. That is the symptom of the reports, on those two objects.
- The other menus that search an inventory were listed by script (199 places in all three assemblies). The test functions that can be handed a seed were read (bait, donation, Omni Plant food, fertilizer, produce for the grocery, sandbox, flowers): each tests the type and reads no part that a destroyed item lacks. The rest ask for other kinds of item.

**Does it explain the fridge? No, not EA's own fridge.** It explains two Store appliances, and it would explain a fridge whose menu a mod builds from the scan's entries. It needs the Garden Station, one identified seed of a mixed stack sold or planted, and no load since. Against it: the reports call them "Unknown Special Seed", and these are known.

## A mod or object that reads the ingredient scan

What EA's scan (`Inventory.GetCookableIngredients`) hands out for each state of a stack [verified, decompiled]. The first item decides: it must be an `Ingredient` and no seed. Then up to three free items follow, cast with `as Ingredient`.

| First item | Behind it | The scan gives |
|---|---|---|
| living seed, unknown | any special seeds, unknown | nothing: the stack is skipped |
| living seed, identified | identified or unknown seeds, also of other kinds | nothing: an identified seed is still a seed |
| fruit | seeds | EA never builds it: `PlantHelper.ShouldStack` refuses a seed on a fruit |
| fruit | fruit of the same kind | the fruit |
| **destroyed `Ingredient` seed** (it has no plant part left, so it counts as fruit) | Money Tree, Death Flower, Omni Plant or Forbidden Fruit seeds | the destroyed one and **an empty entry** for each |
| fruit or destroyed seed | an entry whose object is gone (made by hand; EA's repair at load drops it) | **an empty entry** |
| no item | - | the scan itself throws (`emptystack`, `menuguard`) |

`Key` is a plain field, so a destroyed ingredient can be read; only the empty entry throws.

So a dead entry must exist first, and must have become the first item. Two ways are known: seeds identified in their stack by the Store's Garden Station and then planted or sold, and the refused drag. A third was followed and is closed by EA's window: `DoPlant` takes the seed out with a removal that is refused while the stack hangs on the mouse, but a stack with a seed reserved for planting cannot be picked up. **Picking up, stacking, planting, selling and loading unknown special seeds alone was not found to make one.** That is "none found", not "impossible". The reports say "Unknown" seeds, which speaks against the Garden Station.

Who reads the scan without a test for empty entries:

- EA's **fire pit**: `Roast` reads `Key` in its `Test`, so a click on a fire pit that burns ends without a menu.
- The Store's teppanyaki grill and wood-fired oven, see above.
- The wish and challenge "get the ingredients for a meal" (`GetIngredientsForMealCheckFunction`): the check throws, no click.
- EA's fridge, stove, microwave, food processor and grill test for it.

Compatibility note, "No Fridge Shopping" by ani_ (read in a public source, which may differ from the release): its fridge entry has a random choice that reads the scan without such a test. **By that source a click does not get there**: the choice runs only for an entry without a recipe, and the menu gets only entries with one. It is the entry autonomy tests, so there the household Sim's own choice of a meal would fail, not the click, which is the opposite of the reports. Its entries on stove, microwave, food processor, grill and the two Store appliances use EA's own test, which copes. So it is not shown to be the cause.

Which switch helps: `cookscanlive` alone is enough for every reader above, clicks and autonomy, because no empty or destroyed entry leaves the scan. `menuguard` alone brings the menu back without the entry that failed, and does nothing for autonomy. `onelist` and `dragrefused` stop the way over the drag, `stacksplit` the way over the Garden Station and mixed stacks in old saves; neither covers the other's way, nor a dead entry of unknown origin.

`modfridge-force` (queue `force-modfridge-1222`, NOT RUN) puts an entry written for the test on the fridge that reads `Key` of everything in the scan, and clicks: unknown and identified mixed stacks (controls), a destroyed seed first with a Money Tree or Death Flower seed behind it, and the entry without an object. All switches off, `cookscanlive` alone, all on. It also asks EA's fire pit list in each state.

## How a stack can become empty

Read [verified, decompiled]: `Inventory` (all of it), `InventoryStack`, `InventoryItem`, `ListSorted`, `InventoryModel`, the drag code of `InventoryPanel`, `ItemComponent`, `GameObject.Destroy` / `Dispose`, `PlantHelper.ShouldStack`, both `StacksWith`, `PlantObject`, `DoPlant`, the consignment register, `DoIdentifySeeds`.

- A removal takes the stack out in the same step in which it loses its last item (`RemoveInternal`), whatever the seeds in it are by then. A changed identity makes an item impossible to find, not a stack empty.
- `AddInternal` puts the new stack into the inventory before the item. In between it destroys the item when the owner is an NPC (`testPurge`). An exception there, a reset of the running Sim included, leaves a stack without a list. This is EA's one way found, and it concerns NPCs, not a Sim that is played. No case of it in play is known.
- `CanAddToStack(list)` says yes to an empty list, which would make a stack without a list; every caller in the UI checks for that first.
- Load: `UpdateInventoryDataStructure` (from the post-world initialisers) runs `RemoveDeadItems`, which takes out dead items and stacks with an empty list. So a stack with an empty list does not survive a load. One without a list makes this repair throw, and all inventories after it are skipped.
- Mods: an inventory check like NRaas Overwatch's empties stacks item by item and removes them at the end; an exception in between leaves them. Our spread version of that check (`OverwatchSpread.cs`) did the same; fixed here under `emptystack`.
- **An empty stack does not explain the reports fully.** It holds no seeds, so taking the seeds out would not remove it. The players say that this helped at once.

What the changed identity does leave behind, in EA's code alone: seeds identified in place (Garden Station) and then planted or destroyed stay listed, in the end as destroyed objects; when one of them is the first item, it no longer counts as a seed, and the ingredient scan returns it, with `null` for the Money Trees and Death Flowers below it. EA's fridge copes with that; the Store grill and oven do not (`item2.Key`), nor does a mod that reads those entries, for example one that replaces the fridge menu. That fits "only this Sim", "many objects", "seeds out helps" and "resets do not". It is a candidate, **not proven**: it needs the Garden Station or the like, and a mod or Store appliance.

Consignment: `Ingredient` seeds can be consigned (`ICraft`), Money Tree, Death Flower and Omni Plant seeds cannot. Each is removed on its own with `TryToRemove`; nothing is left behind while the seeds are unknown.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `menuguard` | on | 68000 / 68001 / 68002 | one entry or item that throws no longer takes a whole object menu down |
| `mixedstackfind` | on | 68003 / 68004 / 68005 | a search in an inventory looks at the type of every item, not only of the first one in a stack |
| `emptystack` | on | 68006 / 68007 / 68008 | an inventory stack without items is taken out of the inventory |
| `cookscanlive` | on | 68009 / 68010 / 68011 | the ingredient scan hands out no missing or destroyed item |
| `dragrefused` | on | 68012 / 68013 / 68014 | a drop in the inventory window moves only what left its inventory |
| `stacksplit` | on | 68100 / 68101 / 68102 | an item that no longer belongs to its stack moves to the right one; 68103 moved at load, 68104 destroyed entries dropped |
| `onelist` | on | 68015 / 68016 / 68017 | an item is listed in one inventory, once; 68018 entries dropped at load, 68019 left because reserved |

## menuguard

- Cause: no step of the menu build has a try: one entry, or one bad item in the ingredient scan, that throws ends the click, and no menu opens.
- When: A click runs GetAllInteractionsForActor, BuildInteractions, ValidateInteractionList and PieMenu.TestAndBringUpPieMenu. The meals of a fridge read every stack of the inventory first, and a stack without items throws there.
- Fix: EA's method runs first and its answer goes on unchanged, so a healthy menu is the same menu. Only when it threw is the same work done again entry by entry (item by item in the ingredient scan), and what throws is left out. Eleven hooks: `GetAllInteractionsForActor` of `GameObject` and of `Sim`, `GetAllInventoryInteractionsForActor`, both `BuildInteractions`, `ValidateInteractionList`, `InteractionObjectPair.CompareTo`, `PieMenu.TestAndBringUpPieMenu`, `Inventory.GetCookableIngredients`, `Recipe.CalculateCost`, and `PickObjectTask.ProcessClick`, which only logs. A recipe that cannot be priced at all gets EA's own answer for a dish that cannot be made. `ResetException` always goes on (the game's mscorlib has no `ThreadAbortException` type; one from outside is matched by name). No item is changed or removed. Each kind of failure is logged once, at most 40 kinds per session. Cost without a failure: one extra call and a try per menu step.
- An entry without a definition, and an empty entry, can occur in play [verified, decompiled]. `AddInteraction` takes a definition that is null; `Sim.AddSoloInteraction` stores `def as InteractionDefinition`, which is null for an object of the wrong type; an `AddInteractions` of a mod can hand out null. EA's own menu code then throws in `BuildInteractions`, in `ValidateInteractionList` or in the menu test. The guard leaves such an entry out in all three. The exception of run r22-m7 was elsewhere: `List.Remove` calls `InteractionObjectPair.Equals`, which reads the definition; the test step used it, the menu does not.
- Found with it, three places the first version did not cover: a **Sim's** menu is sorted by path and name before it is tested, so one entry whose `GetInteractionName` throws ended every click on that Sim (now `CompareTo`: such an entry goes to the end and the menu test leaves it out); the active Sim's own entries (`SoloInteractions`) and the entries of an item in an inventory are added in loops of their own.
- Still open: the socials between two Sims, the list of an urn in an inventory and the kinds of object that build their list themselves. A click in the world that fails there is logged as before.

## mixedstackfind

- Cause: Inventory.FindItem, FindItemListNotInUse and ContainsType test the type of the first item of a stack only, and give every item of it to the test function.
- When: Unknown seeds of one rarity stack together (PlantHelper.ShouldStack). An "Unknown Special Seed" stack holds Life Fruit, Flame Fruit and Plasma Fruit, which are Ingredient, next to Money Tree and Death Flower, which are not. MakeGourmetFoodForPet.IsHorseFood then reads a null, each time a Sim of a household with horses weighs that entry of the fridge. FindAll tests each item.
- Fix: EA's search runs first. When it threw, or found an item of another type, it runs once more with the type test on each item, as `FindAll` has it. Any other answer goes on unchanged. The generic `AmountIn<T>` has the same shape; a generic method cannot be hooked, and none of its test functions reads the item without a check.

## emptystack

- Cause: most inventory methods read `List[0]` of every stack, so one stack without items stops searches, adds and removals and each cooking menu; without a list it also ends EA's repair at load for all later inventories.
- Fix: such a stack is taken out, and the inventory window is told as after any removal. Places: `AddInternal` (when it throws), `RemoveInternal` (a stack that lost its last item), `RemoveDeadItems` (before EA's repair at each load; an inventory whose repair throws does not end the others'), and the ingredient scan when it throws. Each removal is logged with the call that led to it: this is how an unknown origin would show up. An empty stack holds nothing, so nothing is lost.

## cookscanlive

- Cause: `Inventory.GetCookableIngredients` tests the first item of a stack only, then casts up to three free ones.
- When: see above. `TeppanyakiGrill` and `WoodFireOven.GetIngredients` read `Key` of each entry and throw on the null; a meal can use up a destroyed fruit.
- Fix: when EA's answer holds a missing or destroyed entry, the scan runs again with EA's two tests on each item. Any other answer goes on unchanged.

## dragrefused

- Cause and when: see "broken stacks from ordinary drags", 1 and the dead click.
- Fix: `InventoryModel.TryInsertNewStackAt`, `TryAddNewStackToInventory` and `TryAddObjectsToStack` leave out items that another inventory still lists; if none is left the answer is no, as when there is no room, and the stack stays where it was. The window draws the origin stack again at its next change (the end of the reservation at the latest), as after any drop EA refuses. `DoPartialDrop` gets the free items first and not more than there are. Fish, gems, insects, metals, collectibles, nectar and books go through the same methods, and so does Buy Mode: nothing here looks at the kind of item.

## onelist

- Cause: `Inventory.AddInternal` never checks whether the item is listed elsewhere, and EA's load repair keeps both entries.
- Fix: an add takes the item out of its old place first (EA's `TryToRemove`); if the add throws, the item goes back. An entry that a Sim has reserved is left alone, because `PlantObject.UnreservePlantablePlantingFailed` destroys a seed whose reservation it cannot find. At load, before EA's repair: one entry of an item listed twice stays (the reserved one, else the first), and an item that names another inventory which does list it stays only there (or here, when only this entry is reserved). An item that names an inventory which does not list it is put back by EA's repair as before; dead entries are dropped by EA's `RemoveDeadItems`. Only entries are dropped, no item is destroyed.

## stacksplit

- Cause: see "identified seeds stay in the wrong stack". EA has the repair for one item (`Inventory.StackStateChanged`, called when a rock is analysed) and does not call it here; it could not find the item anyway.
- Fix: after `DoIdentifySeeds`, and for every inventory at load after EA's own repair, each living item that the first item of its stack does not stack with (EA's `StacksWith`) is taken out and added again with EA's `TryToAddTemporary`. A reservation is set again. If the add is refused or throws, the entry goes back. No item is destroyed. After an identification the destroyed entries of such a stack are dropped first. Any kind of item is covered; `would` counts stacks, `fixed` items.
- Not repaired: a seed that was planted from such a stack by EA's code and is still listed. It is the plant's own seed object, and goes when the plant goes.
- `seedidrestack` (#1400) does the identification half; both can be on, the second finds nothing to do.

## Overlap

- `dragrefused` and `onelist` keep the states from being made; `invfindref` (#1489) finds items in stacks that are mixed already. `familyinvghost` removes destroyed items from the family inventory, `invfindref` and `seedidrestack` keep them from being left behind. `cookscanlive` covers what is already there.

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

`menuguard-force` makes 15 of EA's own clicks (`OnPick`, `OnPickFromInventory`) with one bad entry each: on the fridge an empty stack in the inventory, an entry without a definition and a mod's entry that throws in `Test`, in `GetInteractionName`, in `AddInteractions` or hands out nothing; on the active Sim the same five entries; on a carried apple the four of the mod. The mod's class is the test's own, not EA's. A healthy entry of it must show first. Off: all 15 clicks give no menu (fewer: `UNEXPECTED`). On: every menu is there with all other entries.

`emptystack-force` runs with `menuguard` off in both arms, `menuguard-force` with `emptystack` off, so each shows its own work. `dragrefused-force` goes the way of a player to PARENT, DOUBLE, DEAD / LOST and the full hand, in the calls of EA's window, and
clicks the fridge and the other kitchen objects after each; the other five switches are off in both arms. `onelist-force` runs EA's load repair on three doubled seeds. `stacksplit-force` calls the Garden Station's own method, repairs an old stack, sells a seed EA cannot find and runs the Store grill's test one step later.

Run r22-m9 of `onelist-saveload`: no result. The save was never written: the Grim Reaper was with the household, EA asked first, and the autopilot answered Cancel; the load then asked for a file that was not there. The broken inventories were not the cause: in the same run a save with DEAD, LOST, PARENT and DOUBLE states (all switches off) was written and loaded in 30 s, as in r22-m5, and EA's load repair has no loop that such an entry could keep going [verified, decompiled]. The test now waits until EA would not ask, and until the new file is there.

`onelist-saveload` (queue `force-onelist-saveload-1222`, agent step `onelist_saveload`, ops wreck and census) tests the load repair with a real save.
The active Sim gets by hand: a seed listed twice, one listed with him and in the fridge, a dead entry above a living seed, and an entry that names a stack
that does not exist, with ordinary items before and behind them. The game is saved, loaded with the switch off and loaded again with it on. The census
lists every inventory of the household by item id and compares it with the living items after the wreck. Off: `listed twice` above 0. On: every living item
listed once, no dead entry, none missing. `LOST` in either load is a failure. Built from code, not yet run in game.

## The stress step

`seedstack_stress` (repros `seedstackstress` with all seven switches off, `seedstackstress-on`; queue `force-seedstackstress-1222`): 53 special
seeds from EA's `PlantHelper`, then 200 operations without identified seeds, then 400 with, a save and reload in the middle, fixed random
seeds 1222 and 1223. Operations: planted (EA's `CreatePlantFromSeed`), cancelled, planted while the window holds the stack, plant removed,
sold, consigned and returned, dragged, split, a stack dragged with one seed reserved, given, moved to the fridge and the family inventory and
back, to an NPC, destroyed in place and while reserved, used up by type, stored and given back, exported and imported, sold from the fridge.
After each one every stack is checked. The fridge is clicked every 20 operations and after each one that leaves something wrong; the line says how many of
those clicks came with the Sim's own inventory broken. At most 20 operations run in one step, so that dead entries show early. `CAUSE` = an empty stack or a
click without a menu, `BROKEN` = any other state. Identified seeds: the Garden Station's own method on the Sim's inventory. The first line of the answer holds the counts only,
"seedstack detail" the other numbers. After the reload the off arm may have been repaired once, because a load can set the switches to their defaults. The seeds' kinds come from EA's own random numbers, so two runs do not match exactly. The steps that need a Sim to walk or a Store
object are done by the calls EA makes at that point, not by the interaction; the reservation in the drag is made by the step.

## The probe

`seedfridgeprobe` (agent step `seedfridge_probe`, queue `force-seedfridgeprobe-1222`) empties the active Sim's inventory, turns
all four switches off and then tries, in this order:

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
