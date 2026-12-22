# 8002. Plants on the move, and small kitchen fixes (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PlantCarry.cs`, checks in `PlantCarryChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `crystalcarry` | on | 68070 / 68071 / 68072 | crystal plants and charged crystal flowers keep their charge and colour on a move |
| `plantcarry` | on | 68073 / 68074 / 68075 | a moved mushroom keeps its stage, and a plant its Master Planter and wilt marks |
| `gardenskillcarry` | on | 68076 / 68077 / 68078 | a trip and a move keep the number of bloomed plants and the Master Planter message |
| `storeovenpay` | on | 68079 / 68080 / 68081 | the Teppanyaki Grill and the Wood Fire Oven take a dish whose missing part can be paid |
| `dishlink` | on | 68082 / 68083 / 68084 | a dish lets go of the appliance when its state changes |
| `seedfootprint` | on | 68085 / 68086 / 68087 | looking at the menu of a seed on the ground leaves its footprint on |

68088-68099 are spare.

## crystalcarry

- Cause: CrystalPlant has no export of its own for charge, type and cooldown, and CrystalFlower.ImportContent sets the type without the material.
- When: Moving a house and lot copies use this pair. The plant comes out neutral, a charged flower keeps its power and looks neutral.
- Fix: type, charge and the hours left on the cooldown are written with own keys and put back, with EA's alarm that lowers the charge and EA's method that sets the colour. A charged flower goes through EA's property, which sets the colour too.

## plantcarry

- Cause: Plant.ImportContent sets the stage while the plant has no seed, and three fields are not exported.
- When: SetGrowthState lets only mushrooms stand in the Mycelium stage; without a seed it goes on to Sprout. PlantedByMasterPlanter keeps the weeds away and is gone after a move.
- Fix: after EA's import, when the seed is there, the saved stage of a mushroom is set once more and its progress put back. The Master Planter mark, the wilt mark and the number of mushrooms get own keys. Data without them stays as EA reads it.

## gardenskillcarry

- Cause: Gardening leaves mNumberBloomed and mMasterPlanterIsNew out of its export, its import and MergeTravelData.
- When: Three wishes and challenges read the count. The other eleven values are carried.
- Fix: both values are carried, in the merge after a trip and in the export.

## storeovenpay

- Cause: FindAllIngredients returns at once when the fridge gave at least one ingredient, before it asks for the money.
- When: A fridge with none of the ingredients is fine, one with some of them is not: Sims do not cook there on their own.
- Fix: when EA says no, its own money test for the rest is asked. A dish with an ingredient no shop sells stays refused.

## dishlink

- Cause: CookingProcess.ObjectClickedOnDestroyed(Event) clears the reference before the handler is taken off.
- When: The appliance then keeps the dish alive as long as it stands.
- Fix: the handler is taken off first, then EA's method runs.

## seedfootprint

- Cause: PlantObjectHere.CanPlaceSoil switches it off for its test and on again only when the test fails.
- When: The menu test uses the same method. After a look the seed can be built over or walked through.
- Fix: after a passed menu test the footprint is switched on again. The planting order switches it off itself when it starts.

## Overlap

- `crystalrearm` (#1346) gives a reset crystal plant its alarm back; `crystalcarry` is about the move.
- main hooks `CookingProcess.AddObjectListeners` for its index of dead references and `Skill.MergeTravelData` (the base class); other methods, they stack.
- `customdrinklook` (open) uses the same way to carry values with own keys.
- simler90's core mod (version 242): all hooked methods are in it with the same signatures (the build's reference check runs against it).

## Looked at and left alone

- Imbue Crystal Flower without room leaves without `StandardExit`: `InteractionInstance.Cleanup` makes up for it whenever the flower is still in use by the Sim. No effect in the game.
- Stove and grill, now read (their animations not): the two "find a free one" loops end, both alarms are taken off when the dish leaves, upgrades and the gas leak keep their progress. Nothing to fix.
- Bistro oven, menu, chef and payment read: a dish with an ingredient no shop sells would cost int.MinValue and pay the guest, but the only such dishes of the game (Ambrosia, Angel Food Cake) are not on its menu. Only a Store or mod recipe could do it. Its chef animations were not read.
- Gardening opportunities: the rows of the game's table and the code of their rewards were read, no fault seen; the random quality of the Omni Plant reward is `omniseedquality` (#1238). The delivery tests were not traced one by one.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
