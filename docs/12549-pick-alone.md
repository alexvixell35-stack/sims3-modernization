# 12549. Orders that need a choice from the player's window, chosen by a Sim on his own (2026-12-27)

Status: main cases proven in game 2026-12-27 (`pickaloneno-force`, `pickalone-force`). Sources `mods/ts3fixes/src/PickAlone.cs`, `PickAloneRule.cs` (pure rules, `tools/selftest/pickalone/run.ts`), checks in `PickAloneChecks.cs`.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped (small fix). The stroller, the same bug, is docs/12548.

| Switch | Default | Counters | What it does |
|---|---|---|---|
| `pickalone` | on | would 120535, fixed 120536, errors 120537 | one valid entry of EA's own list is picked when autonomy makes the order |
| `pickaloneno` | on | would 120538, fixed 120539, errors 120540 | the order's test says no on his own where nobody may choose for him, or nobody is there to choose |

## Cause

EA fills the choice only from the player's window (`PopulatePieMenuPicker`). Autonomy never opens it, but the tuning of these orders lets autonomy take them and advertises them. The order then gives up without a choice, some after walking up, and the Sim has spent his decision on nothing. How often this happens is not measured.

## Fix

| Order | Sim of the played household | Townsperson |
|---|---|---|
| Arcade table, play with; cat toy, play with; darts with the group; juice for another Sim | picks a Sim | picks a Sim |
| Sculpt a Sim (costs money) | test says no | picks a Sim |
| Feed a harvestable (also at the box stall gate), add a herb, burn a herb, feed the nanites | test says no | picks the first item of EA's window |
| Offer a bug | test says no | as EA (EA draws a bug itself) |
| Watch personality programming; woohoo and try for baby in the fairy house, hover train and wardrobe | test says no | test says no |

- A Sim is picked from EA's own list for that order: not asleep, not at work, not busy (nothing above an idea of his own in front of his queue), no imaginary friend who is not real. A townsperson never picks a Sim of the played household.
- Darts: EA's body calls the whole group to watch. A townsperson whose group has a Sim of the played household in it does not start it.
- One hook fills the choice: `InteractionCandidate.CreateInstance`, where autonomy turns its choice into an order. One lookup by definition type for each decision.
- The refusal is in the `Test` of the fifteen definitions, so other orders pay nothing. It runs after EA's test has said yes. For the five orders that pick a Sim it asks EA's list a second time then; nothing is written on the worker thread.
- No tuning is changed.

## The player

An order of the player is EA's: same test, same window. With free will on, Sims of the played household can now start the first four orders on their own.

## Not covered

- Orders made by another way than `InteractionCandidate`: the Insane trait's random order (`Autonomy`), and orders a situation pushes. They are as in EA.
- The chosen Sim can become busy between the choice and the start; the order then goes on as after a player's choice.
- With `pickalone` off and `pickaloneno` on, the orders that may be filled still give up as in EA.
