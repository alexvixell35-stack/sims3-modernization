# 2049: EA food data and leftovers defects

2026-12-14. Static: decompiled game code (simler90's core; the touched methods are the same in vanilla apart from
decompiler order), shipped data read from the game's XML (RecipeMasterList `C804E72F531C6AAD`, Ingredients
`918403294B7A0B63`, bar data `270C087EF75701F3` table `Venues`, stand data `A3D1E68D0AEB9106`). Built, not run in game.
Stacked on docs/2044 (`FoodFix.cs`).

Marks: **[verified]** = code or data read end to end; **[inferred]** = follows from it, not checked in game.

Code: `mods/ts3fixes/src/FoodData.cs`, rules in `FoodDataCore.cs`, self-check `tools/selftest/fooddata` (47 rows), repro
`fooddata-check`, forced repros `<sw>-force`, ops `FoodDataCheck status|result`. Counters 23360-23392 (would / fixed /
errors per fix), nothing saved, no save format change.

| switch | default | kind | target |
|---|---|---|---|
| `icecreamveg` | on | data | `Recipe+NonPersistableData.mIsVegetarian` of IceCreamCone, RainbowPop, FreezerBunnyPop, FudgePop |
| `barcrepes` | on | data | `Bartending.BarData.mFoods` of every venue |
| `tofuprep` | on | data | `mRecipeClass`, `mFoodTrayArrangement`, `mCuttingBoardPrepSteps` of TofuDog, TriTipTofuSteak; VegetarianDimSum's props |
| `venuecostfix` | on | data | `mVenueCost` of six recipes |
| `banananectar` | on | data | `IngredientData.NectarValue` of Banana |
| `neverspoil` | on | data | `mCanSpoil` of EP9Empanada, PineappleSpear, FriedPlantains, CubanSandwich |
| `barfoodflags` | off | data | `Bartending.BarData.mFoods` of every venue |
| `adultonlytypo` | on | data | `mAdultOnly` of MacAndCheese, AutumnSalad, BellagianWaffles (found here, not in the hunter's report) |
| `ingrpickfirst` + `hh` | on / on | code | `Recipe.UseUpIngredientsForOneServing`: the existing `FodFridgeHook` (FoodFix.cs), no new swap |
| `registeradultonly` + `hh` | on / on | code | `ShoppingRegister.BuyAndEatFood`, `FoodStoreRegister.ItemDictionary` |
| `putawaydestroy` + `hh` | on / on | code | `Fridge.PutServingContainerInFridge` |

Data items run at every world load (`FoodDataWorldLoad`, the `BoardingSchoolMoneyWorldLoad` pattern, Batch582eLogic.cs).
A value is changed only while it still equals EA's shipped bad value, so another mod's override wins: each item counts
fixed / skipped (the value is neither EA's nor ours: another mod changed it) / errors. A second world load finds the
fixed values and does nothing. Switching an item off does not undo it before the game restarts (EA builds this data
once, at startup). Code items: the base switch never acts for a household, selected or unknown-scope Sim; `hh` widens it.

## 1. `icecreamveg`: vegetarians never get stand ice cream [verified]

- RecipeMasterList rows IceCreamCone, RainbowPop, FreezerBunnyPop and FudgePop have no `Is_Vegetarian` (the fridge snack
  IceCream has it). `BaseFoodStand` skips a non-vegetarian recipe for a vegetarian in both `Food` and `IceCream` stand
  items; docs/2044 `foodstandveg` now applies the same to autonomous buys. All four are the stands' `IceCream` items.
- Fix: `mIsVegetarian = true` on the four. BrainFreeze (EP7 snack) is left as shipped.

## 2. `barcrepes`: "Crepes" on nine bar menus is no recipe [verified]

- `<AvailableFood>Crepes` on CocktailLoungeCelebrity, PrivateVenue, Graveyard, ArtGallery, BeachVenue,
  ConsignmentStore, Salon, Resort and Cafeteria; the recipe key is `Crepe`. The bar menu
  (`BarAdvanced` order `Definition.AddInteractions`) and the NPC order (`Run`) both drop a `NameToRecipeHash` miss.
- Fix (generic): a menu key with no recipe whose key minus or plus a trailing "s" is a recipe becomes that key, unless
  the venue already lists it. In the shipped data only Crepes matches (no two recipe keys differ by a trailing "s").
- **[inferred]** A store recipe or mod that adds "Crepes" itself: the key is known, nothing changes.

## 3. `tofuprep`: tofu recipes prepared with hot dog / steak / fish props [data verified; look inferred]

- TofuDog's row has `Recipe_Class` HotDog, TriTipTofuSteak's TriTipSteak. `Recipe(XmlDbRow)` loads the food tray and the
  cutting board steps from `XmlDbData.ReadData(Recipe_Class)`. The files TofuDog and TriTipTofuSteak exist; a diff with
  HotDog / TriTipSteak shows only the prop names differ (`tofu#tofuWhole` for the hot dogs / steak in `Slot_0` and the
  `Chop_Slot` / `Stuff_Slot` steps). Same tables, same row counts, same `CookingProcess` table.
- Fix: while `mRecipeClass` is EA's, EA's own private `LoadFoodTrayArrangement` and `LoadCuttingBoardPrepSteps` run on
  `ReadData("TofuDog")` / `ReadData("TriTipTofuSteak")` and their results replace the two fields, then `mRecipeClass`
  is set. `mCookingProcessData` stays (identical table).
- Why the rebuild is safe: a saved cutting board keeps `PrepStepIndex` into `CuttingBoardPrepSteps`; the new list has the
  same number of steps, so a board saved mid-prep reads the same index. `FoodTray` reads the arrangement only when it
  creates its props. A tray or board already in the world keeps its props. [verified: CuttingBoard.cs, FoodTray.cs]
- VegetarianDimSum: its own file is identical to DimSum's (fish fillet `fishFilletCod` in `Slot_2` and four
  `Put_LowerRight_Slot` steps). Those values in VegetarianDimSum's own tray and board objects become `tofu#tofuWhole`
  (the prop VegetarianFishAndChips uses in the same slots). Counted as one fix.
- **[inferred]** The props show right in game. Not done (minor, same kind): VegetarianGrilledSalmon `Deco_3`, Veggieburger,
  Goopy Carbonara, SpaghettiWithVeggiSauce `Bowl_Slot`.

## 4. `venuecostfix`: six recipes at the placeholder venue price 8 [data verified; values inferred]

- StuffedTurkey, StuffedTursoykey (level 9), BakedAngelFoodCake, LobsterThermador, VegetarianLobsterThermador (level 10)
  have `VenueCost` 8 and no `RegisterCost`; PumpkinPie has 8 / `RegisterCost` 15. Every other cooked recipe has
  `VenueCost == RegisterCost`, rising with level (level 9: FrenchToast, DimSum 60; level 10: Ceviche 80).
- Readers: `Bartending.GetCostForFood` (venue value x venue multiplier, x8 for a group serving), the EP11 food
  synthesizer on a community lot (`FoodMenuInteractionDefinition`, `item.VenueValue`).
- Fix: turkeys 60, angel food cake and lobsters 80, pumpkin pie 15. `RegisterCost` stays 0 (registers keep not selling
  them).
- **[inferred]** The intended prices (the level's existing price). PeanutButterAndJelly (level 1, 8, no RegisterCost) is
  left: 8 fits a level-1 dish.

## 5. `banananectar`: Banana makes worthless nectar [data verified; intent inferred]

- Ingredients row Banana (Fruit, price 7) has no `Nectar_Value`: the default row gives 0. The nectar maker takes any
  Fruit (`NectarMaker.CanAddToInventory`) and sums `Data.NectarValue`.
- Fix: `IngredientData.NectarValue` (a `readonly` field) 0 -> 7, as Plum (also price 7), Lime and Watermelon.
- The field is set by `FieldInfo.SetValue`. This game's mscorlib `MonoField.SetValue` refuses only literal fields
  (Alloc87Comparers.cs sets a `static initonly` field the same way). The write is read back: a refused write counts as an
  error in the status line (`banananectar=0/0/1`), so the first game run shows it. **[inferred]** until that run.

## 6. `neverspoil`: four stand foods never spoil [verified]

- EP9Empanada, PineappleSpear, FriedPlantains and CubanSandwich have no `Can_Spoil`; the other 16 EP9 snacks spoil, and
  36 of the 39 recipes the stands sell (all but the three EP10 ones here). `PreparedFood.AddSpoilageAlarm` arms the alarm only when `Recipe.CanSpoil`.
- Fix: `mCanSpoil = true` on the four. Ambrosia, pet food and HorseGranola are left (design).

## 7. `barfoodflags`: bar foods only NPCs can order [player side verified; NPC side inferred]

- Burrito, Taco, BloodFruitChowder and ClamChowder (EP3 stand foods: single-serving models, no `Recipe_Class`) have
  neither `Can_Make_Single` nor `Can_Make_Group`. They are on the bar menus of Dormitory, Fraternity, Sorority,
  StudentUnion, RebelHangout, UniversityHangout, NerdShop, Arcade, BaseCampFuture and CommunityLivingCenter (19 entries).
- The player's menu adds an order only per serving flag, so they never show. The NPC order picks from the whole list with
  no flag test, orders a single serving and pays the venue price 8 (a 30-simoleon chowder).
- Fix: such entries leave the menu (generic: a menu food whose recipe has no serving flag). Setting the flags instead
  would also offer them in the synthesizer, buffet and Sim menus that test the flags, without prep data.
- Cost: NPCs at these venues lose 1-4 of their 8-12 foods; every venue keeps at least 6. A mod that gives one of these
  foods a serving flag keeps it on the menu.
- Default OFF: EA listed these foods on the venue menus on purpose, so removing them takes away food EA meant to be
  there. The fuller fix (let the player order them as single servings) needs prep data these recipes lack. The switch
  stays for players who prefer the player and NPC menus to match.

## 7b. `adultonlytypo`: children and teens cannot eat Mac and Cheese, Autumn Salad or Bellagian Waffles [data and code verified; in game inferred]

- The rows MacAndCheese, AutumnSalad and BellagianWaffles have `<AdultOnly>10</AdultOnly>` / `10` / `14`: each equals the
  row's own `RegisterCost`, a value in the wrong column. ColdOne has `x`, the flag form. `Recipe(XmlDbRow)` reads
  `row.GetIsNonEmpty("AdultOnly")`, so all four are adult-only.
- Effect: `Eat`'s test refuses an adult-only recipe to a `TeenOrBelow` Sim (Eat.cs), so teens and children cannot eat
  these three, household Sims too; the snack lists and the synthesizer also hide adult-only food from them.
- Fix: `mAdultOnly` true -> false on the three. A mod that wants them adult-only cannot be told apart (a bool), so the
  switch is the way out.
- **[inferred]** That the extracted RecipeMasterList is the copy the game loads (it has the EP9-EP11 rows), and that no
  player noticed because children rarely get these three: not checked in game.

## 8. `ingrpickfirst`: cooking takes the first ingredient match [verified]

- `Recipe.BuildIngredientList` fills `Ingredient_1..3` in order; `RemoveIngredientFromList` takes the first item that
  is the slot's ingredient or a child of it, the Sim's inventory before the fridge's. `GetCookableIngredients` drops only
  seeds. So a general slot (Fruit, Vegetable, Fish, Ingredient) listed before a specific one eats the specific one's
  item: TriTip (Steak, Vegetable, Potato) uses the Potato as its vegetable and buys a Potato at +50%
  (`kFridgeRestockingPriceMarkupPercentage`). Valuables go first if they come first (Lifefruit in pancakes, a Deathfish
  in fish and chips), and so do items no one eats: Glow Orbs, alchemy plants, horse / unicorn fertilizer and beeswax
  (StewSurprise's `Ingredient` slot).
- Fix, in `UseUpIngredientsForOneServing` (the consumer, swapped by `FodFridgeHook` in FoodFix.cs):
  specific slots first, then general ones, each the cheapest match (`Price` -1, not buyable, counts as the highest; ties:
  EA's order). A general slot skips an item whose `IsEdible` is false, unless it is a fish or the recipe names its key.
  When the result equals EA's pick, EA's `UseUpIngredientsForOneServing` runs (with `butlerfridge`'s lent fridge for a
  butler); otherwise the slots left are priced by EA's own formula (copied: price, or the cheapest of an abstract type,
  plus the markup) and his copy of the rest of EA's method (`FodUseUpPicked`: remove the picked items, buy the rest,
  bill) runs.
- **Kept as a copy (2026-12-16 rework review).** The pick sits inside EA's `CalculateCost` / `BuildIngredientList` /
  `RemoveIngredientFromList`, which `AutShadowChaLists.cs` lists (the autonomy worker runs them), so a swap there would
  run our hook on the worker; no input to EA's method makes its first-match pick give this pick (a general slot before a
  specific one takes the specific slot's item whatever the list order). The copy is now entered only when the fixed
  pick differs from EA's (before the rework every cook with the switch on ran it); the outcome is the same as his PR's.
  Fact request R7-IPF below.
- Report correction: the hunter's rule skipped every `IsEdible` false item. Fish `IngredientData` is built by
  `IngredientData(string key, ...)` (Fish.cs), which never sets `IsEdible`, so that rule would have bought every fish for
  fish recipes. Fish are exempt. Pumpkin and Kelp are `IsEdible` false and are skipped by a general Vegetable slot
  (PumpkinPie names Pumpkin, so it still uses one).
- AutShadow: `RemoveIngredientFromList`, `BuildIngredientList`, `CalculateCost`, `GetCookableIngredients` and
  `IsAvailableFor` are in `AutShadowChaLists.cs` (IL-hashed by `ClosureSweep` in an unknown game module) and none is
  swapped. `UseUpIngredientsForOneServing` is in neither `AutShadowLists` nor `AutShadowChaLists`; it removes items
  from inventories, so it never runs on the autonomy worker. [verified: grep of both lists]
- Scope: the cook, or the fridge's household (the active household's fridge counts as household).
- **[inferred]** The menu's price (EA's `CalculateCost` with no lists) can differ from the charge when the fix skips an
  inedible item and buys instead. Meal quality: the cheapest match may be a lower-quality item than EA's first match.

## 9. `registeradultonly`: registers sell adult-only food to teens and children [code verified; effect inferred]

- `ShoppingRegister.ShowBuyFoodDialog` and the autonomous pick in `BuyAndEatFood` list every recipe with
  `IsAvailableFor(mealTime)` (always true for a snack) and `RegisterValue > 0`; `FoodStoreRegister.ItemDictionary`
  the same. None tests `AdultOnly`. In the shipped data ColdOne (EP9 snack, `RegisterCost` 3) is the one meant as
  adult-only; MacAndCheese, AutumnSalad and BellagianWaffles read as adult-only through the typo of 7b (with
  `adultonlytypo` off this fix hides them from teen and child buyers too, as `Eat` already refuses them). EA's own rule elsewhere: `Fridge_Have` and the snack list hide it from `TeenOrBelow || IsPregnant`;
  `Eat` refuses it for `TeenOrBelow`; `EatHeldFood` (the NPC path after a register buy) does not.
- Effect: an NPC child drinks a ColdOne bought at a register; a household teen pays for one that sits in the inventory.
- Fix: for a teen-or-younger or pregnant buyer, adult-only recipes read `RegisterValue` 0 during EA's call (EA's lists
  skip `RegisterValue <= 0`), restored in `finally`. Nested calls share one hide (a depth count). `BuyAndEatFood` holds
  the hide through EA's buy dialog; should a reset kill the task inside the dialog, the world load restores the values.
  Hooks on the register methods, not `Recipe.IsAvailableFor` (AutShadow list).
- **[inferred]** During the dialog, another Sim's register call sees the adult-only food hidden too. `mRegisterCost`,
  `mAdultOnly`, `mVenueCost`, `mIsVegetarian` and `mRecipeClass` are in the autonomy worker's read set as
  constructor-only fields (docs/data/worker-read-set.csv, class-hierarchy bound): these writes happen on the sim thread,
  the data items at world load.

## 10. `putawaydestroy`: leftovers vanish on an owned lot with no fridge inventory [path verified; frequency inferred]

- `ServingContainer.PutAwayLeftovers.Run` goes on with a fridge on a lot with no household when the active household
  owns it (`RealEstateManager.FindProperty`). `Fridge.PutServingContainerInFridge` animates, then asks
  `LotCurrent.GetSharedFridgeInventory()` (the selected Sim): on a community lot `CanSimTreatAsHome` is false, so null,
  and EA destroys the leftovers. Example: a resort (EP10) the household owns. An owned residential lot with no
  household (a vacation home) gives the selected Sim's household fridge, as EA meant.
- Fix: when that lookup is null before the animation, EA's call is skipped and returns false; Run then puts the held
  leftovers down, as it does on a lot nobody owns. Run adds the Sim to the fridge's use list before each try (three
  tries), so the hook removes it again (else two stale entries stay).
- Not changed: EA's destroy when `TryToAdd` fails on an existing inventory, or when `UnParent` fails (both after
  `RemoveFromWorld`; rare [inferred]). EA's use of the selected Sim, not the actor.

## 11. Checks

- `node tools/selftest/fooddata/run.ts`: 47 rows (the world-load rule, the twin rule, the serving-flag rule, the
  ingredient pick and the adult-only rules, with EA's shipped values, EA's `GetIsNonEmpty` read and EA's pick as mutants).
- Repro `fooddata-check`: switches off, `FoodDataCheck status`, switches on, `status`. Expected: `hooks=3/3 missed=none
  use-hook=1 errors=0 not-found=none`; on a full install `icecreamveg=4/0/0 barcrepes=9/0/0 tofuprep=3/0/0
  venuecostfix=6/0/0 banananectar=1/0/0 neverspoil=4/0/0 barfoodflags=19/0/0 adultonlytypo=3/0/0` (fewer with packs
  missing).
- `FoodDataCheck status`: the 3 swaps of `ApplyFoodData` (each refused one with Patch's reason, `missed=`), `use-hook`
  (the `UseUpIngredientsForOneServing` swap `ingrpickfirst` rides on), how often each code fix acted this session, per
  data item fixed / skipped / errors, and the switches.
- check-live-map maps `ingrpickfirst` to the three `ApplyFoodData` hooks (its `ShortcutOn` literal is in FoodData.cs);
  its live hook is `FodFridgeHook`, checked by `FoodFixCheck` (`hooks=12/12`).
- Forced repros `<sw>-force` for ten fixes (all but `putawaydestroy`), queue `tools/harness/queues/force-pr1124-1221.json`,
  agent step `<sw>_force` (ForceFoodDataHandlers.cs). A data item gets EA's shipped value back and the world-load pass
  re-runs for that item; `ingrpickfirst` cooks with a general slot before a specific one; `registeradultonly` lists a
  register for a teen. Proof: `FoodDataCheck result` lines in ts3native.log, would (off) and fixed (on) up, errors 0.
  `putawaydestroy` needs a Sim animating at a fridge on an owned resort lot; its counters (23390-23392) show it in normal
  play. Built from code, not yet run in game.

## 12. Still inferred

- Everything in game: nothing was run. That the swaps go in (`hooks=3/3`) and that `NectarValue` accepts the write.
- The marked items above: tofu props in game, the venue prices, Banana's value, the NPC side of `barfoodflags`, the
  `adultonlytypo` effect, the `ingrpickfirst` price display, the register dialog window.

## Fact request R7-IPF (2026-12-16, what would let section 8 drop its copy)

- Methods: `Recipe.CalculateCost(List<Ingredient>, List<Ingredient>, ref List<Ingredient>, ref List<Ingredient>, out List<IngredientData>)`,
  `Recipe.BuildIngredientList`, `Recipe.RemoveIngredientFromList`.
- Questions: (1) their callers in the game DLLs, and which of them the autonomy worker reaches (AutShadow closure); (2)
  whether a ts3fixes swap of `RemoveIngredientFromList` or `BuildIngredientList` with a sim-thread test (`Fixes.OnSimThread`)
  keeps AutShadow's closure check passing (docs/218 §5 ClosureSweep: is an own swap of a listed method accepted, and does
  the worker then run the hook); (3) `BuildIngredientList`'s exact pick order (slots in order; the Sim's list before the
  fridge's; the first child-or-self match), and whether it yields.
- Why: with (1)-(3) answered, `ingrpickfirst` can choose its items in a scoped hook on EA's `BuildIngredientList` (or
  `RemoveIngredientFromList`) on the sim thread only and let EA's `UseUpIngredientsForOneServing` and `CalculateCost`
  do the rest, so `FodUseUpPicked` and `FddCost` (EA's pricing formula) go.

