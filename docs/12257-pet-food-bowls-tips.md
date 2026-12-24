# 12257. Food and tips that go wrong when an order ends early (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PetFoodBowls.cs`, check in `PetFoodBowlsChecks.cs`. Each hook is installed, with an
original stub, only when its switch is on at load. No tuning value changes and no number of ours. All code claims are [verified, decompiled] unless
marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `catstealshare` | on | 115400 / 115401 / 115402 | a cat stopped while stealing from a platter gets only what it ate, and no serving is gone |
| `gourmetused` | on | 115403 / 115404 / 115405 | a portion of gourmet pet food fills one bowl and is destroyed when it is used |
| `babybowlagain` | on | 115406 / 115407 / 115408 | a full baby bowl left after a cancelled order can be served |
| `tipgone` | on | 115409 / 115410 / 115411 | nobody tips a pool player or street painter who stopped during the walk to the jar |

115412-115429 are spare.

## catstealshare

**EA.** `ServingContainer.StealFoodPet.Run` has two branches.

- A single plate: `StealFoodLoop` takes one food unit each `kTimeToStealFoodPet / FoodUnitsFullServing` (shipped: 20 minutes, 15 units), so a cat that is
  stopped has eaten only what it had time for.
- A platter (`ServingContainerGroup`): `DoTimedLoop(kTimeToStealFoodPet)`, then `DecrementServings()` and hunger + max. The result of the loop is stored
  and not asked. A cat stopped after one minute has taken a whole serving and gets 100 hunger points for it.

**Fix.** When the loop was broken off, `DecrementServings` is skipped and the cat gets the part of the serving's hunger that belongs to the food units it had
time for: after 8 of 20 minutes 6 of 15 units, so 40 of 100 points. A theft that runs to its end is EA's, unchanged. That the platter loses no serving is our
choice: EA has no value for a part of a serving.

**How.** The start of the loop is seen through a private stage of the order: EA asks the active stage once a tick, only inside the loop. The stage is never
complete, not in the order's list and never saved. The end is `DecrementServings` (platter, `PizzaBox`, `Cake`), called in the cat's own task with an exit reason set.

**Known flaw.** EA fills the stomach in the line after `DecrementServings`. The hook sets the right value when `Run` returns, so the cat has the whole serving's hunger
during the short exit animation. If the cat is reset in that animation, the right value is still set.

**A platter that is taken away while the cat eats.** When it is destroyed and the cat's order only gets an exit reason, the cat gets its share. When the cat is reset, `Run` is left
before the serving, and nothing is given.

### With the maintainer's patch

The maintainer's list of core patches has one for the same line: `o1-steal-food-pet-group-dish-only-when-loop-completes` (`99_o1_servingcontainer.ps1`,
`docs/data/ilpatch-convert.csv`). Its text is not in this repository; the reading here is from its name [inferred]: serving and hunger only when the loop completes.

- It is not one of the patches that ts3native applies (`mods/ilpatch/specs` has no such file), and the simler90 core we have (UPDATE242) still has EA's lines. So today
  both can be active only with a core built from that list.
- **Then our fix stands down.** Its only entry is `DecrementServings`, which that `Run` does not call after a loop that was broken off. The counters stay 0, no share is given and no
  serving is taken: the patch's rule holds. A theft that runs to its end is the same in both.
- There is no double share in any order of loading: ours is one value written once, computed from the hunger before EA's line, not an amount added on top. It is written only when our hook
  has skipped a serving in the same run.
- The difference for the player with that core: a stopped cat gets nothing instead of its part.
- The off arm of the repro then has no bug to show and ends in `NOBUG`. That is not a failure of this fix.

## gourmetused

**EA.** `PetBowl.FeedPetGourmet.DoFoodCost` is `Inventory.RemoveByForce(mFoodToUse); return true;`.

- The result is not asked. Two orders with one portion (two bowls, or two pets fed from the menu) hold the same object; the second one fills its bowl for free.
- Nothing destroys the portion. `RemoveByForce` leaves it as an object without a place, and it goes into the save. No clean-up of EA's was found that takes `PetFood` away.

**Fix.** Before the cost: when the order's portion is no longer in the inventory, the order takes another portion of the same dish. EA's menu shows two portions of one dish as one
entry, so both orders hold the first of them. With no other portion the order fails, as EA's does when the money for dry food is missing. After the animation the used portion is destroyed; EA reads
its quality before that.

**Not changed.** Portions left in old saves stay: it was not checked whether live pet food (packed Sims, the household inventory in build mode) can look the same.

## babybowlagain

**EA.** "Serve food" at the high chair makes a `BabyBowl` at the food processor, then gives the order `ServeHeldFood`. When that is cancelled on the way, the bowl is put down. `CanBeFedToBabyTest`
refuses a `BabyBowl` by its type, so a full bowl can only be thrown away. EA leaves no reason; ours is that its order takes every dish to the food processor and the bowl has been there [inferred].

**Fix.** The bowl is in the list again, with the rest of EA's test: cooked, not spoiled, not in use, a dish that can be learned, no pet food. The order picks it up as EA does and gives `ServeHeldFood`
directly.

- A bowl that stands in a high chair or is in somebody's hands is never offered. Normally the toddler counts as its user; after a reset he may not, while the chair still holds the bowl.
- The free baby food has no recipe and stays refused.
- EA's menu still wants a food processor on the lot.

## tipgone

**EA.** `PoolTable` and `GraffitiSurface` ask for a performer only in the menu test, before the walk to the tip jar.

- Pool: `ResetGame` leaves `mCurrentShooter` set. A player who stopped during the walk is still paid, at a jar that is gone.
- Mural: `RemovePainter` sets the painter's level to 0, so `kTipAmountPerLevel[level - 4]` throws before money moves: script error, no tip.

**Fix.** `RouteToTipJar` counts as failed when nobody performs at its end, for the tip order and for the tip while watching pool (`DoWatchAction`).

**When the performer stops during the tip animation itself** (after the walk): the pool player is still paid; the Sim was at the jar in time, and there is no error. At a mural EA's script error
stays, no money moves. Neither is changed here.

## Overlap

By title and doc none of these open PRs has the same switch; the hooked methods were compared only for #1525.

- #1525 (`highchairbowl`) hooks `ServeHeldFood.Run`, `GiveBabyFood.Run` and `DestroyBowlCallback`; we hook `ServeFood.Run` and `CanBeFedToBabyTest`.
- #1203 (`petbowlowner`), #1479 (`petfoodtest`), #1240 (`jazzparamremap`), #1720 and #1673 (murals).

simler90's list of changed methods (`docs/data/mod-method-diff.csv`) has no row for `StealFoodPet.Run`.

## Repro

`<switch>-force` for the first three switches (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Off must give `verdict: BROKEN`, on `verdict: FIXED`, errors 0.

- `catstealshare-force` spawns a cat, puts a platter on a counter and stops the cat after 8 sim-minutes at it. Its hunger is set to -50 at that moment and read when the order ends:
  the run of 2026-12-24 (off arm) lost a serving, but the cat was at 35 when it was stopped, so EA's 100 points were cut off at the maximum and the test gave no verdict. The end of a full theft is not tested.
- `gourmetused-force` is SIMULATED: EA's two orders are made with one portion but not given; EA's `DoFoodCost` is called for each, and after the first one the end of our hook on
  the fill animation. Nobody walks and no bowl is filled. The choice of another portion of the same dish is not tested.
- `babybowlagain-force`: the NPC carries the bowl and is stopped before the chair. No toddler is fed.
- `tipgone` has no repro: read in EA's code, not forced in game. EA pays at the end of a walk to the tip jar, so no single call reaches the case.

First game run (2026-12-23): no verdict, all faults of the test. The pet food was destroyed on its way into the inventory of an NPC; the food
processor was put on the floor and belongs on a counter; the walk to the pool table's tip jar was cut short. Now the food goes in with
EA's call that keeps it, and an order that is refused says why. The reason for the cat's refused order is not known yet: the test now takes a cat at home first and tries the order as autonomy gives it.
