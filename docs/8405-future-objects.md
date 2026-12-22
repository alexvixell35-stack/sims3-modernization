# 8405. Objects of Into the Future (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FutureObjects.cs`, checks in `FutureObjectsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `hologroupgenre` | on | 71130 / 71131 / 71132 | a holo-adventure seen with a group or a date gives its moodlet and has its sound |
| `hologroupprice` | on | 71133 / 71134 / 71135 | the group price of a holo-adventure is the sum of what each Sim pays |
| `synthprogramdone` | on | 71136 / 71137 / 71138 | a cancelled "Program Recipe" teaches the food synthesizer nothing |
| `synthautonew` | on | 71139 / 71140 / 71141 | a Sim who programs a recipe by himself takes one the machine does not know yet |
| `futureupgradecarry` | on | 71142 / 71143 / 71144 | food synthesizer and sonic shower keep their upgrades when they are packed |
| `sonicjetreset` | on | 71145 / 71146 / 71147 | a reset turns off all jets of the sonic shower |
| `cleanupbase` | on | 71148 / 71149 / 71150 | a broken off shower upgrade or night in a sleeping bag leaves nothing behind |
| `almanacqueststeps` | on | 71151 / 71152 / 71153 | the Time Almanac knows the later steps of a future quest too |

71154-71189 are spare.

## hologroupgenre

- Cause: the show reads its genre only from the definition for one Sim; the orders for a group and for a companion carry the genre in definitions of their own, and without a genre there is no moodlet.
- When: Everybody in the group pays, and nobody gets "Saw a Great Holo-Adventure" or "Saw a Terrible Holo-Adventure".
- Fix: the genre is read from those definitions too, before EA's show begins. The base class for film and theatre does the same.

## hologroupprice

- Cause: the loop over the group adds the price of the one who asks each time, while at the door each Sim pays for himself.
- When: With Complimentary Entertainment on one Sim the menu shows a wrong sum, and the test for enough money refuses a group that could pay (or lets one in that cannot).
- Fix: while EA's two loops run, each call for the price gives that of the next Sim of the household in the group. What each Sim pays at the door does not change.

## synthprogramdone

- Cause: the result of the timed work is only passed on to EndCommodityUpdates; the recipe, the notice and the count for the challenge come in any case. "Improve Meal Quality" right below has the test.
- When: Cancel after a second: the recipe is there, and one of the 20 for the challenge is counted.
- Fix: EA's method with one change: recipe, notice, challenge count and event come only when the work was finished.

## synthautonew

- Cause: the choice for an autonomous "Program Recipe" is made from all five recipes, known or not, and also above the skill of the Sim; the menu leaves the known ones out.
- When: The Sim works half an hour for nothing, and it counts for the challenge.
- Fix: the choice is made among the recipes that the machine does not know and the Sim has the skill for. If there is none, EA's choice stays.

## futureupgradecarry

- Cause: neither class writes its upgrades to the data that EA uses for a packed object, unlike the machines with an upgrade component.
- When: Move with the furniture, or place a saved house: programmed recipes, meal quality, Power Cleanse and the colour of the shower are gone. A normal save keeps them.
- Fix: both write their upgrades under keys of their own and read them back. EA's readers skip unknown keys, so the data stays readable without this mod. Copying a machine in Buy Mode goes the same way and copies its upgrades too, as it does for machines with an upgrade component.

## sonicjetreset

- Cause: DoReset stops only the front jet; the side jets of "Power Cleanse" stop only at an event of the animation.
- When: A Sim is reset in the shower: the side jets go on for good.
- Fix: EA's own StopFullShowerFX runs first.

## cleanupbase

- Cause: the Cleanup of the two does not call the one of EA's base class, which gives the object free and removes the progress meter and running motive changes.
- When: An error or a reset in the middle leaves the shower or the bag in use and the meter over the Sim.
- Fix: after the two Cleanups the one of the base class runs, if the order had begun.

## almanacqueststeps

- Cause: the lists of "in progress" quests hold the first two of the four steps, and for the way back to normal only the first of two.
- When: On step 3 or 4 the almanac offers the same quest again as if it were new. A click cancels the running step and starts at step 1.
- Fix: the missing steps count as in progress. The way out is the quest list: cancel the quest there and the almanac offers it again. EA's lists in the tuning file are not changed.

## Overlap

- `GameObject.ExportContent` and `ImportContent` are also hooked by fix/genielamp; both call the original and look at other classes.
- `FutureFoodSynthesizer.RouteToOpen` has an older hook; it is used here as it is.
- simler90's core mod changes none of these methods (docs/data/mod-method-diff.csv).

## Looked at and left alone

- `ShowVenue` (film, theatre, concerts) also multiplies the price of the one who asks, and there the money itself is taken that way. A leader with free entertainment then brings his family in for free. It cannot be told from the code whether EA wanted that; not changed.
- The followers of two groups at once share one definition object, so the later group's genre wins. Rare; not changed.
- 17 other Cleanups that do not call the base class: each of them ends its motives and its use of the object in every normal way out. Only the two above also show a progress stage.
- "Recalibrate" at the observatory counts a player's cancel as done: the only result is an offer of a quest that can be rejected. "Raise Defense Grid" there asks for a quest that EA's data does not have.
- "Power Cleanse" does not ask whether the Sim may change clothes: `GetOutfitForClothingChange` asks. Not a bug.
- All 92 opportunities of the pack: the events, interactions and moodlets they name exist and are sent.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
