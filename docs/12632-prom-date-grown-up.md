# 12632. A prom date who grew up before the prom still counts (2026-12-31)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PromGrown.cs`, check in `PromGrownChecks.cs`. No tuning file changes, nothing new in a save.
Bug of the game. Mutation run: skipped.

| Switch | Default | Counters (grown-up dates counted / not counted / errors) |
|---|---|---|
| `promgrown` | on | 121130-121132 |

## What happens

The prom is announced days ahead, and teens ask each other out in that time (`PromSituation.AddPromDate`). `GetPromDate` checks later only that the date is alive. A date who became a young adult in between

- is still brought to the played teen's house on the evening,
- is not at the prom, which is for teens,
- and is still offered there as the one to become a couple with ("Seal the Deal", `SetPartner`).

A teen who grew up himself is still the date of the other one, who then waits for him.

## The fix

`GetPromDate` answers "no date" when one of the two is no longer a teen. Everything else follows from the game's own code for teens without a date: they can ask somebody else, and at the prom they came alone. The entry in the prom's list stays until it is overwritten or the prom is over.

Teens who were already a couple before the birthday are not touched.
