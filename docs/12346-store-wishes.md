# 12346: Store meals, song request tips and Anglers at the wishing well

2026-12-23, built, NOT RUN. `mods/ts3fixes/src/StoreWishes.cs`, all three switches ON (EA bug fixes), read per call. Slots 117861-117890: would / fixed / errors.

| Switch | Slots | Player effect | Downside |
|---|---|---|---|
| `storecookwish` | 117861-117863 | food from the Store's wood fire oven and deep fryer counts for cooking wishes | a burnt meal counts as cooked too, as at the Store grill |
| `djrequesttip` | 117864-117866 | a tip for a requested song counts for "Earn n in tips with your DJ Booth" | none found; at the money limit (99,999,999) only what the household really got counts |
| `wellangler` | 117867-117869 | an Angler at the wishing well waits 15 % less for a bite and gets the pond's extra fun | the extra fun is hardly seen (below) |

## storecookwish

- Cause: `WoodFireOven.WOBake.Run` and `DeepFryerVegas.DeepFry.Run` send no `kCookedMeal`. `TeppanyakiGrill.TGCook.Run`, `ToyOven` and `ServingContainer.PushFollowUpInteractionFinishedPreparation` (stove and all prepared food) do.
- Hooks: `WoodFireOven.GetRecipeFood` (its only caller is the end of the cook order) and `DeepFryerVegas.FinishDeepFrying` (only after a finished batch). A broken-off order reaches neither.
- Sent once per dish: `CookedMealEvent` with cook, dish, quality and recipe, as the stove does. Burnt: `kBurntMeal` after it, as the grill does.
- The trap: EA's wishes "with perfect ingredients", "with fresh ingredients" and "with fish" walk `CookingProcess.ChosenIngredients`. That list is null in every dish made by `CreateFinishedFood`. The throw is caught in `EventTracker.ProcessEvent`, which then removes the wish's listener. So while our event is out, the dish has a list with one unknown ingredient (neither fresh nor perfect nor a fish), and afterwards null again. Those wishes stay open and unharmed.
- The Store grill sends its event without that care and still has the fault. Not touched here.
- "Make a perfect meal" stays open: the oven's best quality is Outstanding (`GetFoodQuality`).
- A fried dish that still goes to the ice cream machine is counted when it is fried, not again.

## djrequesttip

- Cause: `WaitForRequest.GiveTipWithoutATipJar` pays the DJ and sends nothing. `WatchDJForTips.AttemptToGiveATip` pays by the same table and sends `kEarnXTipsWithYourDJBooth`.
- EA keeps the amount in a local. It asks `DJTurntable.GetDJLevel` right before it pays, and nothing waits from there to the method's end. So the household's money is noted at that question, and the rise at the end is the tip. The note is valid only for the same task and booth.
- No event when the tipper is played: EA then pays the DJ nothing.

## wellangler

- Cause: `WishingWell.FishHere` is a copy of the pond order without its two Angler lines.
- Numbers, all EA's and read from its fields at run time: extra fun `kAnglerFunPerHour` (shipped 10), wait times `kPercentTimeReductionAnglerCatchFish` (shipped 0.85). The well's own waiting time (45 +/- 15 minutes) stays the base.
- Shipped tuning of the well: it lists the trait Angler as a reason to fish there, like the pond's. Nothing speaks against the bonus. Its fun is 100 an hour for everybody (pond: 5), so 10 more is little; the shorter wait is the real gain.
- The pond's "Commercial Fisherman" bonus is missing at the well too. Left out.
- Hook: `FishHere.LoopFunc`. The fun entry of the order is the mark that the first wait is done; it is saved and ends with the order.

## Dropped: garlicbath

A bath does not clear garlic breath. EA's text for the moodlet names the toothbrush ("time to scrub away that garlic with a toothbrush"), and brushing teeth clears it. Showers clear it too, but the bath was given later moodlets (mosquito repellent, fleas) and not this one, and the sonic shower and the sauna don't clear it either. No sign that EA wants it for all baths.

## Repros

`storecookwish-force`, `djrequesttip-force`, `wellangler-force`, queue `storewishes-1223`. EA's Store classes stand on the body of a toy xylophone.

- `storecookwish`: EA's end of a meal is called directly at the oven (good, burnt) and at the fryer. Controls: a stove meal counts once; a fryer without a dish counts nothing.
- `djrequesttip`: EA's tip with walk and payment. Control: a watcher's tip.
- `wellangler`: EA's loop is called with a time and a bite without a fish. Control: a Sim without the trait. No pond order is run.
- Not covered: whole cook, fry or fishing orders with the Store's animations, a promised wish that comes true, a save and load in between.
