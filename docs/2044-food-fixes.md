# 2044: ten EA food defects

2026-12-14. Static: decompiled game code (the same in simler90's core), shipped tuning read from the game's XML. Built, not run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game.

Switches (all default on), one pair per fix: `foodenhancekeep`, `menumavenbuff`, `naturalcooklearn`, `vegretchtest`,
`foodstandveg`, `culinarydiscount`, `nectarmealstack`, `restaurantcompanionmeal`, `butlerfridge`, each with an `...hh`
switch; `favfoodrange` alone (section 9). The base switch never acts when a household, selected or unknown-scope Sim is
involved; the `hh` switch widens it to them (each is an EA bug and the fix keeps EA's own path). Code:
`mods/ts3fixes/src/FoodFix.cs`, rules in `FoodFixCore.cs`, self-check `tools/selftest/foodfix` (71 rows), repro
`foodfix-check`, status op `FoodFixCheck`. No counters, nothing saved, no save format change.

Shipped values used below: buff strength per meal tier Neutral 10, Nice 15, Very Nice 20, Great 25, Excellent 30,
Outstanding 35, Perfect 50; Star Chef factor 1.5; Good / Great / Amazing Meal moodlet at 10 / 25 / 40; nectar bonus 5;
Culinary discount levels 7 (own restaurant) and 9 (all restaurants), discount 0.5.

## 1. `foodenhancekeep`: enhancing a meal drops the cook's perks [verified]

- `CookingProcess.SetQualityAndFoodPoints` (the cook step) calls `UpdateQuality()` (tier and buff strength from the
  food points), then multiplies `BuffStrength` by the Star Chef factor and raises `Quality` one tier for Menu Maven and
  one for the EfficientChip trait (never past Perfect).
- `UpdateQuality()` sets both from the food points only. EA calls it again after each enhancement:
  `ServingContainer` Kick It Up A Notch (Natural Cook), Super Spice, Add Herb, Sweeten It Up (honey).
- Effect: enhancing can make a meal worse. A Star Chef's Excellent meal (45, Amazing Meal) gets a herb and reaches
  Outstanding points: 35, Great Meal. A Menu Maven's Excellent meal whose points stay Great drops back to Great.
- Fix: after EA's `UpdateQuality` outside the cook step (a counter set around `SetQualityAndFoodPoints`), the tier and
  strength are recomputed by the cook step's rules from the new points and the preparer's current perks (Cooking skill
  Star Chef / Menu Maven, EfficientChip). Nothing changes when EA's result already matches. Burnt food and synthesizer
  meals (`ObjectClickedOn` is a food synthesizer) stay EA's; so does a meal whose preparer is not in the world.
- Scope: the preparer.
- **[inferred]** The perks are read when the meal is enhanced, not when it was cooked (nothing is stored): a cook who
  became Star Chef in between gets the factor. A meal made by `CreateFinishedFoodFromRecipe` with a preparer (its
  quality was set by hand) gets the preparer's perks when it is enhanced; EA's own recompute drops that quality anyway.

## 2. `menumavenbuff`: a Menu Maven meal keeps the lower tier's strength [verified]

- In the cook step the Menu Maven / EfficientChip bump comes after `BuffStrength` was taken from the map. Everywhere
  else EA keeps `BuffStrength = map[Quality]` (`UpdateQuality`, `CreateFinishedFoodFromRecipe`, the debug setter).
- Effect: a Menu Maven's Perfect meal gives Outstanding's 35 (Great Meal), not 50 (Amazing Meal).
- Fix: after EA's cook step, when a bump happened, `BuffStrength` is the bumped tier's entry (times the Star Chef
  factor as EA casts it).
- Scope: the cook.
- One rule (`FodTier`) serves sections 1 and 2, but they act at different moments (cook step, enhancement), so each
  has its own pair: either can be switched off alone. The enhancement step uses section 2's choice for the strength.

## 3. `naturalcooklearn`: Natural Cooks never learn level 2+ recipes by eating [verified]

- `Recipe.LearnFromEating`: `RandomChance01(1 - TraitTuning.NaturalCookTraitChanceToLearnRecipe * level)`.
- The tunable's comment: "Range: Float values below 0.1f ... assuming 100% at level 0 and subtracting this tunable
  percentage for each level thereafter"; code default 0.05. The shipped XML has **0.50**: level 1 50%, level 2 and up 0%.
  The restaurant tunable next to it ships 0.08, inside its range.
- This is a data typo fix: for a Natural Cook, EA's method runs with the code default 0.05 (95% at level 1, 50% at level
  10) while the shipped value lies outside the commented range (not below 0.1); a tuning mod inside the range is kept.
  The static is set for the call and put back after it.
- Scope: the eater.

## 4. `vegretchtest`: a vegetarian retches at a meat-free recipe [verified]

- `ServingContainerSingle.BeforeEatingCallback` (every plate, `EatHeldFood`) retches when the eater is vegetarian and
  `!Recipe.IsVegetarian || !StartedByVegetarian`: a salad made by a non-vegetarian counts as meat.
- EA's two siblings test `!IsVegetarian && (!HasVegetarianAlternative || !StartedByVegetarian)`
  (`TraitFunctions.VegetarianTraitEatingMeatCallback`, the Disgusted buff after the meal, and `Food`'s eat score).
- Fix: the retch is skipped when the sibling test says no meat (EA's body is the retch alone). The fix only removes
  retches EA gives, never adds one.
- Also (cheap): `FinishedEatingCallback` gives vegetarians in the eater's room the "Disgusted By Meat" topic for any
  recipe that is not vegetarian, the veggie version of a meat recipe included. For that version the topic is taken back
  from the vegetarians who did not have it before the call. Only that case does any work.
- Scope: the eater (retch); each bystander (topic).

## 5. `foodstandveg`: food stands sell vegetarians meat when they buy alone [verified]

- `BaseFoodStand.BuyAndEatFoodStandFood`: the autonomous branch takes a random item from `GetAvailibleFoodGuids`. Neither
  `ConcessionsStand` nor `ResortFoodStand` filters meat. The buy dialog skips meat for a vegetarian
  (`ShowBuyFoodDialog`), and so does the Food Truck's autonomous pick (`FoodTruckBase`).
- Effect: a vegetarian buys a hot dog or hamburger and gets Disgusted and Nauseous.
- Fix: after EA's `GetAvailibleFoodGuids` (both stands), meat food and ice cream items are dropped for a vegetarian, the
  dialog's own test. The dialog gets the same list it would build anyway. An empty list buys nothing (EA's path).
- Scope: the buyer. The base switch covers NPC buyers.

## 6. `culinarydiscount`: the top Culinary level loses the restaurant discount [verified]

- `Restaurant.GetCostForSim`: `level == Culinary.kLevelToGetDiscountAtAllRestaurants || (level >= kLevelToGetDiscountAtWork
  && own restaurant)`. Code default 10, shipped 9: at level 10 the discount holds only at the Sim's own restaurant.
- Fix: above that level, a price EA left at full gets EA's discount (`(int)(cost * kChefDiscount)`). A price EA already
  changed (Discount Diner, owner, own restaurant) is kept.
- The method is already swapped by `RhHhCostHook` (`CloudedRabbitHoleHousehold.cs`, only with `kCloudedRabbitHoleHousehold`).
  That hook carries the fix; `ApplyFood` runs after that file's Apply and swaps the same hook when it did not, so the
  method is swapped once. With nothing parked the hook's lend is a no-op.
- Scope: the Sim paying.

## 7. `nectarmealstack`: a meal takes the nectar's bonus twice [verified]

- `BuffMeal.OnAddition` with Good Nectar up: the meal gets the nectar bonus once (its own stack), then the nectar's
  branch sets the nectar's `HasStacked` and adds the bonus to `bi`, the meal, again. `BuffGoodNectar.OnAddition`, the
  mirror, gives each buff one bonus.
- Effect: meal +10, nectar +0 instead of +5 each (same total while both are up; the split matters when one ends).
- Fix: when that branch ran, the second bonus moves from the new meal (not in the mood yet: `BuffManager` adds its value
  after `OnAddition`) to the nectar through EA's `ChangeMoodValue`, which moves the mood with it.
- Scope: the Sim. Not touched: `BuffGoodNectar.OnAddition` raises a live meal's value without the mood pair; `mooddrift`
  (docs/191) already corrects that drift.

## 8. `restaurantcompanionmeal`: a vampire dining companion gets no Sated [verified, corrected 12-14]

- Host: `EatHere.AddMealBuffAndSolveHunger` gives a vampire Sated (and no Meal), anyone else Meal unless Divine Meal.
- Companions: `RestaurantInteraction.AddCostAndBuffsForOtherSims` sets the vampire thirst motive (updated for vampires)
  and adds Meal for everyone. For a vampire that Meal never lands: `BuffMeal.ShouldAdd` calls `Buff.ShouldAdd`, which
  refuses a buff whose `DisallowedOccults` holds the Sim's occult type, and the shipped Meal buff has
  `DisallowedOccults = Vampire`. So the vampire companion's thirst is met but it gets no moodlet, where the host gets
  Sated. (First write-up said the companion gets Meal; the forced check `companionmeal` showed EA's own refusal.)
- Fix: `BuffMeal.ShouldAdd` for a vampire whose current interaction is `EatInRestaurantWith` (the only Meal source while
  a companion sits in the restaurant, EA's own test before the buff) adds Sated as the host branch does; Meal stays
  refused, as EA refuses it.
  The hook sits on the buff because `RestaurantInteraction<T>` is a generic class (no swap of one here).
- Scope: the companion. Not covered: a carried child (its interaction is not `EatInRestaurantWith`).

## 9. `favfoodrange`: generated Sims never get the first favorite food [verified]

- `SimDescription.RandomizePreferences` (from `Genetics.MakeSim`, every generated Sim): `GetValue(RandomUtil.GetInt(1,
  Length - 1))`, both ends inclusive. `CASCharacter.GetInstalledFavoriteFoodList` keeps only foods with a recipe, so
  index 0 is Bellagian Waffles (no "None" recipe), not None.
- Fix: after EA's pick, an extra roll of 0 .. n-1 that comes up 0 picks index 0: every installed food 1/n.
- One switch, no `hh`: it acts on a Sim being generated (no household yet) or outside a player household.
- Left (CAS, the player's Sims): `CASLogic` randomize (`random.Next(1, Length)`), `CASCharacter` random preferences (UI
  assembly, same roll) and `CASLogic.ChangeFavoriteFoodToVegetarian` (`for (i = 1; i < Length - 1)`, skips both ends).

## 10. `butlerfridge`: a butler never cooks with the employer's fridge [verified, static]

- Path: `ButlerSituation.ButlerCook.BeginCooking` -> `Babysitter.PushPrepareFoodInteraction` -> the nearest food-prep
  object's `CreatePrepareFoodInteraction` (fridge: `Fridge_Have`, actor = the butler) -> `Recipe.UseUpIngredientsFrom`
  -> `UseUpIngredientsForOneServing`, which reads `sim.Household.SharedFridgeInventory`.
- Service Sims live in the service NPC household (`Service.InitialServiceNpcSetup`); every household gets a shared fridge
  inventory at `Init`. So the butler reads that empty fridge, buys every ingredient, and EA's own `sim.Service is Butler`
  branch bills the lot's household. The employer's stock is never used.
- Fix (reworked 2026-12-16; his PR's hook ran a retyped copy of the method): EA's `UseUpIngredientsForOneServing`
  always runs. For a butler on a lot whose household is not his own, the butler's service household holds that
  household's fridge object (the one EA bills) for the length of EA's call, then its own again (in a `finally`). The
  object goes into the `Household` field behind `SharedFridgeInventory`, found as the one instance field of the
  property's type; when there is not exactly one such field, or the property does not read the employer's object back
  after the write, nothing is changed and EA's method runs as it is. Rules: `FoodFixCore.OnlyOne` / `SwapHolds`.
- Same result as his copy: EA's pick, removal, buying and butler billing, with the employer's fridge (his `butlerfridge`
  forced check k10: off = the employer's item kept and 27 paid, on = the item used and 17 paid).
- [inferred] EA's call reads the fridge only through `sim.Household.SharedFridgeInventory`, does not yield, and
  nothing else reads the service household's fridge during it. Fact request R7-BF below.
- Scope: the employer household (the active household needs `butlerfridgehh`, on).
- **[inferred]** That the service household's fridge stays empty in play. Not changed: the grill path (`Grill_Have`
  tests `Actor.IsNPC` first, so an NPC cook there uses and pays nothing).

## 11. Looked at, not built

- `SetQualityAndFoodPoints`'s food synthesizer branch sets `Quality` by hand after `UpdateQuality` but leaves
  `BuffStrength` at the points' tier (design of a gadget meal; not in this batch).
- The CAS-side favorite food rolls (section 9).

## 12. Checks

- `node tools/selftest/foodfix/run.ts`: 71 rows (household gate, each rule, EA's formulas as mutants).
- Repro `foodfix-check`: switches off, `FoodFixCheck status`, switches on, `status`. Expected: `hooks=12/12 missed=none
  errors=0 not-found=none`.
- `FoodFixCheck status`: the 12 swaps in place, each refused one with Patch's reason from the applied log
  (`missed=`), per fix how often it acted this session, and which file swapped `GetCostForSim`.
- Forced repros `<sw>-force` for eight fixes (all but restaurantcompanionmeal and butlerfridge), queue
  `tools/harness/queues/force-pr1120-1221.json`, agent step `<sw>_force` (ForceFoodHandlers.cs). Each turns its switch
  off, then on, and runs EA's method once on NPCs. Proof: `FoodFixCheck result` lines in ts3native.log, would (off)
  and fixed (on) counters up, errors 23200 at 0. restaurantcompanionmeal and butlerfridge need a running restaurant
  visit or butler visit, so foodfix-check only arms them. Built from code, not yet run in game.

## 13. Still inferred

- The in-game effect of all ten fixes: nothing was run in game.
- That each hook goes in (`hooks=12/12`): the targets resolve at build time, the swap itself runs in game.
- Sections 1 and 10 as marked; section 8's single source of Meal during `EatInRestaurantWith`.

## Fact request R7-BF (2026-12-16, for the rework of section 10)

- Method: `Sims3.Gameplay.Objects.FoodObjects.Recipe.UseUpIngredientsForOneServing(Sim, ref List<Ingredient>)` and the
  `Household.SharedFridgeInventory` getter.
- Questions: (1) does the getter return one instance field of `Household` unchanged (which field)? (2) does
  `UseUpIngredientsForOneServing`, or anything it calls (`CalculateCost`, `Inventory.RemoveByForce`, `Ingredient.Create`,
  the notification), yield or read the cook's household fridge in another way (`Lot.GetSharedFridgeInventory`, a cached
  inventory)? (3) does the `SharedFridgeInventory` object keep a back reference to its household that the removal uses?
- Why: the reworked fix lends the employer's fridge object to the butler's service household for EA's call. A getter
  that is not a plain field read makes the fix do nothing (EA's purchase, the bug stays); a yield would let another task
  see the lent fridge; a household back reference would matter only if the removal reports to it.

