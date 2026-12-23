# 8001. Gardening (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/GardenFixes.cs`, checks in `GardenFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `roommatetend` | on | 68020 / 68021 / 68022 | a roommate asked to tend the plants goes to the nearest plant that needs it |
| `dormantchain` | on | 68023 / 68024 / 68025 | tending, watering and fertilizing pass over dormant plants and go on to the next |
| `neighborwater` | on | 68026 / 68027 / 68028 | neighbours water their garden once a day, as EA planned, on lots in view |
| `harvestquality` | on | 68029 / 68030 / 68031 | the Efficient chip and the Science skill raise the quality of a harvest, as tuned |
| `waterkeepmost` | on | 68032 / 68033 / 68034 | rain, the Garden Station and a unicorn never lower the water of a plant |
| `waterfloor` | on | 68035 / 68036 / 68037 | the water of a neglected plant stops at the lowest value of the scale |
| `seedpickeven` | on | 68038 / 68039 / 68040 | a random seed is picked evenly, and a mushroom roll gives mushrooms only |
| `seedhelperall` | on | 68041 / 68042 / 68043 | the collection helper shows spawners with Money Tree and Death Flower seeds too |
| `plantseedkeep` | on | 68044 / 68045 / 68046 | a planting order that fails gives the seed back, and leaves the seed of another order alone |
| `compostquality` | on | 68047 / 68048 / 68049 | the compost of the Garden Station takes the quality of the ingredients into account |
| `roommatemeal` | on | 68050 / 68051 / 68052 | a roommate asked to cook takes a fridge that is free and works |

68053-68069 are spare.

## roommatetend

- Cause: SocialCallback.OnAskRoommateToAccepted always takes the first plant of the lot, and the menu asks whether the asker could tend a plant, not the roommate.
- When: When the first plant needs nothing, or is dormant, the order is refused and the roommate does nothing after saying yes. A roommate without the Gardening skill fails every watering test.
- Fix: EA's order stays when the first plant needs tending and the roommate can do it. Otherwise the nearest plant that passes EA's `TendTest` for the roommate is used. A roommate without the skill gets it first, as EA's own watering order does (`WaterPlant.Run`). The menu entry shows only when there is something this roommate can tend.

## dormantchain

- Cause: WaterTest, TendTest, OptimumFertilizeTest and CanActorFertilize do not look at dormancy, the menu tests of the same orders do.
- When: The chain takes the closest plant by the first kind of test and is then refused by the second: in a garden with some dormant plants it stops there. A servo or a gardener is sent to a plant it may not touch.
- Fix: the four test methods answer no for a dormant plant. The menu tests of the same orders keep EA's answer, so the greyed entry with "dormant" stays. This also covers `GetAPlantThatNeedsTending` (servo orders, own idea and social), `Lot.MakeSimGardenOutside` and the roommate menu. Weeding has no dormant rule in EA's code and is left alone.

## neighborwater

- Cause: Lot.MakeSimGardenOutside asks for dry soil, but the plants of NPC lots are set to 50 each day and 50 counts as wet; it also asks for a Gardening skill that most do not have.
- When: EA has an own timer with an own time window for it, and a trait that is left out. It has never sent anybody.
- Fix: when EA's order found nothing, the nearest living plant that is not dormant is watered, wet or not, and the skill is taught by the order as usual. One plant per lot and day. Only for NPCs, and only when the plant is in view: no walk is started on a lot nobody sees. The wet rule is lifted for that one Sim and plant until the order ends.

## harvestquality

- Cause: PostHarvestHarvestable and ManipulateHarvestable treat what was picked as a HarvestPlant, which is the plant, not the fruit.
- When: The tuned chance (kQualityBoostRateGardening, up to 10 percent) is never used. The fallback for the chip writes a field that GetQuality does not read when there is a plant part.
- Fix: one step up on the plant part, which is what `GetQuality` reads, in the way of EA's `HorticultureExperiment`. Never past Perfect. The chance is EA's.

## waterkeepmost

- Cause: four places set the water to 100, also when it is higher.
- When: A Master Farmer waters to a higher level. Soil.OnSprinkled asks for less than 100 first, as all of them should.
- Fix: the higher level is put back after the daily growth in rain, both sprinklers of the Garden Station and the unicorn's blessing. The dragon's version (`BabyDragon`) is written into a long order and is not covered.

## waterfloor

- Cause: the daily drain has no lower limit.
- When: The time to water is (100 - level) / 200 of the tuned time, so the scale ends at -100, which is also EA's own debug minimum. A forgotten plant takes several times the tuned maximum.
- Fix: after the daily growth a level below -100 is set to -100.

## seedpickeven

- Cause: PlantHelper.CreateRandomPlantables walks on from an entry that does not fit, and does not check the second list at all.
- When: The plant after a row of mushrooms comes up more often than the others. A mushroom roll can give a ripe Death Flower or a Money Tree Seed that is not marked as a seed.
- Fix: the entries that do not fit are left out first, then one is picked. The share between plants and the second list stays EA's. A mushroom roll stays among mushrooms. When nothing has to be left out, EA's own code runs.

## seedhelperall

- Cause: SeedSpawnerRarity.SpawnerType counts only Ingredient.
- When: Those seeds are PlantableNonIngredient and come from the same spawners.
- Fix: `PlantableNonIngredient` counts as a seed there.

## plantseedkeep

- Cause: UnreservePlantablePlantingFailed destroys a seed that the inventory search misses, and a second order on a reserved seed frees it on its way out.
- When: The search misses a seed that was identified in a mixed stack.
- Fix: a seed that is still in the inventory is only freed; one that is outside goes back in. An order that could not reserve its seed no longer touches it on its way out. `DoPlant.CleanupPlantInstances` uses the same method and is covered.

## compostquality

- Cause: GardenStation.GetFertilizerInfo adds up raw values.
- When: Fertilizing by hand uses GetFertilizerQualityMultiplierAndAdditionalDays on the same objects.
- Fix: EA's multiplier and extra days per ingredient, averaged as before, at least one day.

## roommatemeal

- Cause: the same method takes the first fridge of the lot.
- When: With two fridges or a food synthesizer the first may be broken or in use.
- Fix: the first free, unbroken one. With one fridge, or a good first one, nothing changes.

## Overlap

- `plantdormanttime`, `weathermanagerthrow` and others on main hook `Plant.EvaluatePlantGrowth` and the rain pass; the hooks here stack on them. The rain pass of main already asks for less than 100 first.
- `tendskip` / `tendclip` (main) change how a plant is reached, not which one is picked.
- `seedidrestack` (#1400) and `invfindref` (#1489) keep the inventory search from missing a seed; `plantseedkeep` covers what is left.
- `omniseedquality` (#1238) is about the quality of a reward seed, `harvestextras` (main) about extra harvests.
- simler90's core mod (version 242): all hooked methods are in it with the same signatures (the build's reference check runs against it).

## Looked at and left alone

- A Life Fruit made by unicorn fertilizer starts from a neutral seed: EA carries over the stage and the water and nothing else, on a chance event. What else should be kept is not shown by its code.
- The rain pass over all fires, Sims and soils: main's `rainsheltercheap` already tests the water level before the shelter.
- The tend chain copies its list of done plants and tests against it: one step per watered plant (minutes of game time), small lists. Not worth a hook.
- Two listeners per seed spawner: two events per seed taken or planted, a few dozen spawners. Not measurable.
- "Plant here" makes a soil object per click: one object per menu.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
