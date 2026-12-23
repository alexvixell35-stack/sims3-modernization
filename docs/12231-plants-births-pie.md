# 12231. Plants that stay ripe and empty, a broken-off home birth, the pie contest look, revived mushrooms (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PlantBirth.cs`, checks in `PlantBirthChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Evidence for plantbareripe [verified, decompiled]: the leaf rescue in `Plant.UpdateSeasonalState` runs only for a plant with a bare look (`PlantLargeTree`), `CrystalPlant.CreateHarvestables` asks only for frost, and `MoneyTree.CreateHarvestables` asks for nothing. Shipped tuning: a plant counts as bare below half of the leaf cover.

No second harvest: a stuck plant has never borne the fruit it is ripe for, so nothing was counted towards its lifetime yield. The repair makes no fruit; the plant has to grow through its last stage again. A plant that was picked, or whose fruit was eaten, still has its timer or has moved on, and is not taken. A used-up plant is not taken either, because EA's state change would kill it. `PostHarvest` is not used: it kills a death flower bush and takes the food of an omni plant.

What birthbabyshow does not claim: when the parent is only reset, and stays in the world, EA's Cleanup finds a safe place in nearly every case and shows the baby. Then the only thing missing is the baby's footprint, and other Sims walk through it. There `MakeBabyVisible` gives it back.

What the repro of mushroomrevive cannot show: the game gives no way to read which shape an object has. It proves that the shape of the stage is set again, not how the mushroom looks.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `plantbareripe` | on | 114600 / 114601 / 114602 | bushes, vines and mushrooms that ripen while the trees are bare bear fruit; one left ripe and empty by it grows again after a load |
| `birthbabyshow` | on | 114603 / 114604 / 114605 | a home birth that is broken off shows the baby |
| `piefacefresh` | on | 114606 / 114607 / 114608 | each pie contest starts from the clothes and hair of that day |
| `mushroomrevive` | on | 114609 / 114610 / 114611 | a revived mushroom looks alive at once |

114612-114649 are spare.

## plantbareripe

- Cause: the season check marks every plant as bare when the trees lose their leaves, but only the large trees have a bare look, and only they are put back when that happens. HarvestPlant.CreateHarvestables makes no fruit and starts no timer for a plant marked bare, although it has already reached the harvest stage, and growth only moves plants on that are not at that stage.
- When: Seasons, a tomato, grape or lettuce plant outside that reaches its harvest stage on a morning without frost, from about the middle of autumn to the first quarter of spring. It has no fruit, cannot be harvested and does not grow on, also not in summer.
- Fix: The bare flag of a plant without a bare look is lifted for the moment in which EA's own body makes the fruit, and put back after it. The amount, the count towards the lifetime yield and the timer are EA's. A plant that frost holds dormant bears nothing, as before, and the large trees stay as they are. Once per load, one minute after it, every plant that is alive, ripe, empty, without a timer and still allowed to bear gets EA's own `DeleteHarvestables`, the call that ends a harvest stage nobody picked and that EA uses for the large trees when their leaves fall. The plant goes back to full-grown (mushrooms to mycelium), keeps its dormancy, and grows on. The minute is our own number: it lets the fruit hang on its plants again first.

## birthbabyshow

- Cause: all newborns of a home birth are made first, taken out of the world and hidden. Each one is shown at the end of its own birth order. The Cleanup of that order puts the baby in a safe place, but not when the parent has no posture any more, which is so when he or she is removed from the world, and not when no safe place is found. The order around it shows nobody when it breaks before the single orders are queued.
- When: The mother, or the father of an alien baby, is removed from the world during a birth at home. The baby is in the household but nowhere to be seen; with twins that goes for both.
- Fix: A baby that is still hidden when its birth order cleans up gets EA's own two steps after EA's Cleanup: a safe place, then `MakeBabyVisible`. The pets' birth does that for a whole litter in its Cleanup. The order around the single ones does the same for a baby whose own order never got into the queue. A birth that runs to its end is not touched, and nothing happens while the world is being closed.

## piefacefresh

- Cause: the look with pie on the face is made from the current clothes only when the Sim has none yet, and nothing ever removes it.
- When: A Sim takes part in a second pie eating contest, days or weeks after the first. When the eating starts he jumps into the clothes and hair of the first one, and keeps them until the next change of clothes.
- Fix: The old pie look is removed first and EA's body makes a new one from what the Sim wears, as EA does for the skating boots of the half pipe. It stays when the Sim is wearing it, or wears another special outfit whose number would move.

## mushroomrevive

- Cause: a dead mushroom gets another shape, all other dead plants another material. SetAlive sets back the material only.
- When: Supernatural. A dead mushroom is revived by a Green Thumb, a unicorn, or the reviving rain of the climate machine. It lives but looks dead until its next growth stage.
- Fix: After a revival that leaves the mushroom in its stage, the shape of that stage is set again. When EA moves the plant to another stage, EA has set the shape already.

## Overlap

- `moneytreestuck` (#1877, docs/12200) does the same repair for money trees only. Money trees are left out here, and they have their own `CreateHarvestables`, so the two do not meet.
- `plantdormantflip`, `plantroofshelter` and `plantdormanttime` (docs/593, in main) change the dormant flag and the time of the last check in `UpdateSeasonalState` and `EvaluatePlantGrowth`. Neither method is hooked here, and the dormant flag is only read.
- `shroomslots` (docs/593, in main) hooks `CreateHarvestablesLoop`, which EA's body calls inside this hook. They stack.
- The open garden branches (`fix/garden1222`, `fix/gardenround1222`, `fix/plantcarry1222`) hook watering, tending, harvest tests and the move of plants, none of the methods here.
- `malebirthrepush` (#1599) reads `InternalHaveBabyHome` and does not hook its Cleanup.
- `birthroute` (docs/558, in main) works on how a birth starts and is ordered again. Of the Cleanups it hooks only the hospital's.
- docs/data/mod-method-diff.csv lists no change of simler90's core mod in the methods hooked here.

## Looked at and left alone

- The belly after the first of twins at home: `twinbellyshape` (docs/582, in main, on by default) covers it already. Nothing added.
- The reviving rain of the climate machine also turns plants green that have given their whole yield; they never bear again. Decided: left as EA has it.
- A used-up mushroom that this rain revives keeps the dead shape, for the same reason.
- A save made with a mushroom that is alive and looks dead: it gets its shape at the next growth stage, as before.
- Plants on lots that tend themselves are moved on by EA's own `AutoGrow` by chance; the repair may do it earlier.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
