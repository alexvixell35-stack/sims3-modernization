# 12258: meals that are left standing

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/MealsLeft.cs`, checks `MealsLeftChecks.cs`,
repros `ForceMealsLeftHandlers.cs`. No tuning value changes, no numbers of our own. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `platecancelspoil` | on | 115430 / 115431 / 115432 | a meal whose order is cancelled while it is plated gets its quality and spoils like any other |
| `putawaynohome` | on | 115433 / 115434 / 115435 | "Put away leftovers" is not offered where the fridge has no place for the food |
| `stovepotclear` | OFF | 115436 / 115437 / 115438 | anybody may clean a burnt pot, pan or baking dish off a stove |

115439-115459 are spare.

## platecancelspoil

- EA [verified, decompiled]: when the food is done, the plate is in the Sim's hand. Then `CheckForCancelAndCleanup` comes, and only after it
  `ServingContainer.PushFollowUpInteractionFinishedPreparation`, which sets quality and food points, starts the spoilage timer and reports the
  cooked meal. After a cancel (by the player or by a more urgent order, `ExitReason.CancelExternal`) all of this is missing: neutral quality,
  and no timer. Servings taken from the dish have none either.
- Places, by a search for every caller of `CookingProcess.CreateFinishedFood` and every `CheckForCancelAndCleanup` in the two gameplay
  assemblies: `Grillable_Grill.Run`, `Microwave_Cook.CreateFinalCookingObjectAndExit`, `BowlLarge_Prepare.PreparationFinished` (twice: the bowl
  as its own serving dish, and a plate filled from it). `Stove.DoneCookingWithStove_CreateContainerWithFood` and
  `CuttingBoard_Prepare.Process_Done` finish the meal without the test, and EA's put-down handles the cancel. Store objects were not searched.
- Fix: one hook on `InteractionInstance.CheckForCancelAndCleanup`. For these three orders, when the Sim is cancelled and holds a done dish
  without a timer, the dish is finished with EA's own calls (timer, quality, "Thank For Cooking" topic, `CookedMealEvent`). Then EA's clean-up
  runs as before. The dish is not put into the inventory and no next meal of "make many" starts: the order was cancelled.
- A bowl that is still being mixed is left alone (`BeingUsedAsServingContainer` is false).
- Save: the timer is EA's own persisted alarm with EA's own callback, so it goes into the save and works without the mod. Food that already
  lies in a save without a timer stays as it is: it can't be told from food that EA keeps fresh on purpose.
- Food from the future's food synthesizer gets no timer in the lines read here, with or without a cancel. Another question, left alone.

## putawaynohome

- EA [verified, decompiled]: `PutAwayLeftovers.Definition.Test` asks only for some fridge on the lot. `Run` picks the dish up and gives up when the
  fridge's lot has no household and is not a property of the active family. The Sim puts the dish down again.
- One case is worse: on a community lot that the family owns `Run` goes on, but `Lot.GetSharedFridgeInventory` gives nothing there (it wants a
  residential lot), and `Fridge.PutServingContainerInFridge` then destroys the dish.
- What EA does in the sibling case: `Stove.CommonMakeTest` does not offer cooking when `GetSharedFridgeInventory` gives nothing. The same here:
  the order is not offered. It is not made to work, because such a fridge has no storage of its own.
- Hook: `PutAwayLeftovers.CanContainerBePutAway`, the last line of the test, not the test itself: `lotscanorder` (#1495) swaps the test and
  calls this method, and the leftovers part of #1782 asks it too. Only a dish in the world is refused; one that is on its way into a fridge
  (`CanAddToInventory`) keeps EA's answer.

## stovepotclear

- EA [verified, decompiled]: the clean-up tests of pot, frying pan and baking dish refuse everything on a stove, and `CookingProcess.InteractionTest`
  lets only a Sim with the skill for the recipe take it up again. While it stands there nobody else can cook on that stove. Most stoves catch
  fire first; a fireproof one keeps the burnt pot.
- EA excludes the stove on purpose, so this is OFF by default. With it on, the entry "Clean Up" is there when the food is burnt and the stove
  is not in use and not charred. Food that is not burnt stays protected. Sims may also do it on their own, with EA's own limits (no Slob).
- The Sim goes to the place EA cooks from, takes the pot, and the stove is turned off as when a cook takes his pot: else its timer, flame and
  smoke went on. Until 2026-12-24 the fix used `CarrySystem.PickUp`, which refuses everything on a stove (a `Stove` is no `ISurface`): the
  entry was there, but the order ended at once and the pot stayed. Seen in the game run of that day (allowed True, stove free False).
- Food on a grill has no clean-up entry at all in EA's game: left out.

## Tests

`<switch>-force` with the queues `force-<switch>-1223`; `platecancelspoil-save` (queue of the same name) reads the timer before and after a
save and a load. `stovepotclear-force` needs a package with the switch on. The microwave, the bowl, the frying pan and the baking dish
have no repro of their own: they share the code with the grill and the pot.

First game run (2026-12-23): no verdict for `putawaynohome` and `platecancelspoil`, both faults of the test. The fridge of the test was asked
for in the tick it was placed, and nobody checked that it stood on the community lot; now it must stand there, it is placed a step earlier
and EA's list of the lot must know it. The meal from the grill was looked for on the lot the cook is on, but he had walked on; now the whole world is searched.

Second game run (2026-12-24): again no verdict, faults of the tests. The household lot was refused by EA's test (which line of it is not known), and the
cook left the grill before the dish was found. Now nothing is walked: `putawaynohome-force` calls `CanContainerBePutAway` itself, and
`platecancelspoil-force` puts EA's finished dish into the Sim's hand and calls `CheckForCancelAndCleanup` (SIMULATED).
