# 12586. Less memory thrown away by five busy functions (2026-12-28)

Status: proven in game 2026-12-28 (forced run solo-2227a). Source `mods/ts3fixes/src/LessGarbage.cs`, check in `LessGarbageChecks.cs`. No tuning file changes, nothing new in a save, no collector setting.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `lessgarbage` | on | 120717 would / 120718 walk style / 120719 motive bars / 120720 Sim panel / 120721 town list / 120722 motive tables / 120723 errors |
| `motivebuf` (docs/584 §5) | on (was off) | 2729-2732 |

## Cause

Every time scripts have used about 270 MB of new memory, the game stops everything for 0.7-1.4 s to look for memory it can use again. `[GcWho]` (docs/12585) counted who used it in 8 minutes of play in Bridgeport (1,523 MB, 10 such stops):

| Function | MB | Why |
|---|---|---|
| `SimRoutingComponent.UpdateWalkStyle` | 220 | reads `SortedList.Values` 129 times a call; each read makes a new object |
| `Motives.UpdateMotives` and `UpdateMotiveLerp` | 190 | copy all motives of the Sim into a new list at each call |
| `OccultManager.GetSimOccultInfo` | 75 | 24 strings and 12 icon keys for each motive or mood change of a family member; they depend only on the species |
| `Household.EveryHumanSimDescription` | 69 | the list starts empty and grows step by step; the town statistics ask for it often |
| `Sim.UpdateMotiveTunings` | 43 | the same with a table, for each Sim that appears |

## Fix

Same results, without the copies. The Sim panel object is kept per Sim: two take turns, both are set back to a new object's content before EA's code fills in the life state. `motivebuf` existed already (default off, not measured); it is on now. `SlicedPass` walks an array as it is instead of copying it first (44 KB in the hourly inventory pass, which on its own caused a stop).

## Test

`lessgarbage-force`: for every Sim in town the answer through the hook against EA's own; the bytes a call of both. The number of long stops needs a long natural run with `[GcWho]` on.

## Result (solo-2227a, Bridgeport)

| | off | on |
|---|---|---|
| Sims checked / with a life state | 93 / 8 | 92 / 8 |
| answers that differ from EA's (walk, bars, panel, town, 441 motive rows) | 0 | 0 |
| bytes a call, walk style | 2457 | 0 |
| bytes a call, Sim panel | 1536 | 0 |
| bytes a call, list of all Sims | 3584 | 1024 |

The byte numbers are rough: the game reports its memory in steps of 4 KB (the panel read 1536 and 2457 for the same EA method). For the motive bars it gave 0 in both, so that saving is not shown. `motivebuf`: 1,998 updates in the run, 0 errors (its compare switch was off). Errors 0.
