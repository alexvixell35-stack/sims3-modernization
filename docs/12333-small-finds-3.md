# 12333: small finds, part 3: nectar rack for sale, the Sleeping Elixir in the altar bed, expensive art, the best harvest, the mood in golf

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/SmallFinds3.cs`, checks `SmallFinds3Checks.cs`
(`SmallFinds3Check run`, `SmallFinds3Check result`), repro steps `mods/ts3agent/src/plugin/Handlers/ForceSmallFinds3Handlers.cs`. No tuning value changes.
Counters are would (switch off) / fixed (switch on) / errors. All hooks are always installed (`Fixes.Apply`) and read the switch per call.

## `nectarracksale` (default ON: EA bug fix; 117341-117343)

- **Player sees:** a rack full of the family's own nectar is set to "for sale" or "for tasting" in build mode, and all bottles in it are gone.
- **Cause:** both orders switch on EA's daily refill, and the refill starts with `Inventory.DestroyItems()`.
- **Fix:** before the order runs, the bottles move to the family inventory of the lot's household, by EA's own move (`Inventory.TryToMove`): it takes a bottle out first and puts it back when it is refused, so none can be lost or doubled. If a Sim is just holding one of the bottles, the order ends and the rack stays normal; a second click works.
- **Unchanged:** the switch between for sale and for tasting, and EA's refill every day. A lot without a household has no family inventory: there EA's order runs as before.
- The family inventory has no limit, so it can't be full.

## `altarelixir` (default ON: EA bug fix; 117344-117346)

- **Player sees:** a vampire drinks the Sleeping Elixir and gains energy in the altar bed no faster than without it. In a bed the elixir triples it.
- **Cause:** the altar's order multiplies by the trait and by lavender only; the lines for the elixir are missing.
- **Fix:** when the Sim falls asleep in the altar, the running energy gain is multiplied by EA's own factor (3).
- **The hook** sits on `Sim.SetIsSleeping(bool)`, because the altar's order has no method of its own there. All beds, naps, tents and pet beds call it, once at falling asleep and once at waking (EA's clean-up can call it a second time with false). Everything but the altar's own order leaves after one comparison. The factor belongs to the running order: EA ends it on waking, cancel and reset.

## `artvalue` (default ON: EA bug fix; 117350-117352)

- **Player sees:** the value of expensive paintings and sculptures from the catalogue hardly moves.
- **Cause:** EA picks the largest change of a day by value: 2 below 100, 15 from 100, 50 from 1000. An `else` is missing: the line for 15 also runs after the one for 50.
- **Fix:** EA's method runs with the 50 for art worth 1000 or more. The chance to lose value (44 %) stays.

| Value 1000 or more | before | after |
|---|---|---|
| change per day | 0 to 15 up or down | 0 to 50 up or down |
| on average per day | +0.9 | +3 |

- **Paintings, sketches and photos by Sims, and sculptures by Sims,** have methods of their own (`ImageObject`, `SculptureComponent`): a fixed gain per day, no steps by value, so no missing `else`. They don't change.

## `harvestbest` (default ON: EA bug fix; 117353-117355)

- **Player sees:** in the collection of the Collecting skill, "Best Quality Grown" goes down again after a worse harvest.
- **Cause:** EA compares and keeps the better quality, and the last line of `CollectedFromHarvest` then writes the newest one over it.
- **Fix:** after EA's method the better quality is put back. The number and the highest value were right. A best quality already lost in a save comes back with the next harvest that good.

## `golfmood` (default OFF; 117347-117349)

- **Player sees:** the mood changes a golf shot only at 100 and more, and a bad mood makes a beginner's shot longer.
- **Cause:** a division in whole numbers gives 0 below mood 100, and the table's low value (negative) is taken away instead of added.
- **Fix:** from the low value at mood -100 step by step to the high value at 100.
- **Why off:** EA has no comment on what was meant; the direction is our reading of the shipped numbers. And good moods get worse: at mood 100 every level but the last hits shorter than today.

Yards added, today > fixed:

| Golf level | mood -100 | 0 | 50 | 100 |
|---|---|---|---|---|
| 0-1 | 20 > -20 | 20 > 15 | 20 > 32 | 90 > 50 |
| 2-4 | 15 > -15 | 15 > 17 | 15 > 33 | 80 > 50 |
| 5-6 | 8 > -8 | 8 > 21 | 8 > 35 | 66 > 50 |
| 7-8 | 4 > -4 | 4 > 23 | 4 > 36 | 58 > 50 |
| 9 | 1 > -1 | 1 > 24 | 1 > 37 | 52 > 50 |
| 10 | 0 | 0 > 25 | 0 > 37 | 50 |

## Downsides

- `nectarracksale`: a rack that was a shop and is normal again still holds EA's bottles; these move to the family too when it becomes a shop again. The player can take them by hand today; now it takes fewer clicks.
- `artvalue`: expensive art can also lose up to 50 on a day, not only 15.
- `golfmood`: see above, off.
- `altarelixir`, `harvestbest`: none found.

## Dropped

- Gems that vanish when a Sim breaks a space rock: open PR #1693 (`boardgems`) already does it.
- The genie's banish and the swimmers next to a boat: both already in main (`geniebanish`, `boatstaleswimmer`).
- The Sleeping Elixir in the sarcophagus: that order's own energy change is 0, there is nothing to multiply.

## Test
Each switch has a forced repro `<switch>-force`; the queue `smallfinds3-1223` runs all five in one session. Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. A line with "setup:" is no verdict.

What the repros don't show: `golfmood` asks EA's table and plays no golf. `altarelixir` is SIMULATED: nobody walks or lies down; EA's altar order is made for a resident, and its start of the energy gain and of the sleep is called without and with the elixir's moodlet (the first run found no place for the Sim beside the altar). `artvalue` is SIMULATED: it makes a painting of the catalogue by its key (base game, 0x6E7), out of the world, and calls EA's daily method 1500 times per price instead of waiting days (the first run on 2026-12-24 found no bought art in the world; the second, r38-big01, was stopped by a check of the test's own that took this painting for art with another way of counting. That check is gone: the control with prices 20 and 500 shows whether EA counts by steps). `harvestbest` calls EA's harvest record with three apples and reads the record, not the window. Not covered: a lot without a household, a rack in use, waking by a reset, save and load.
