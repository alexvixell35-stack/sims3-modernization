# 3204: a scoring exception no longer removes an ad for every Sim (scorethrowkeep)

2026-12-22. Decompiled code only. Built, NOT RUN in game. Default ON. Counters 32848-32852 (block `fixes-32848`,
32853-32855 spare). Code: `mods/ts3fixes/src/ScoreThrowKeep.cs`, check `ScoreThrowKeepChecks.cs`, repro
`scorethrowkeep-force`, queue `tools/harness/queues/force-scorethrowkeep-1222.json`.

## Cause

`Autonomy.ScoreInteractionsForCommodity` walks the commodity list of a map (the lot's map, a Sim's map, an inventory
map) and calls `CalculateScoreAndAddToCandidates` for each pair. Any exception other than a reset ends in
`commodityInteractionMap.RemoveInteractionForObject(iop)` [verified]. The map is shared by every Sim, so a throw caused by
one actor's state takes the ad away from everyone until the map is rebuilt (object re-added, lot reload), with no visible
error. The lead names two such actor-state throws: party scoring reading `host.LotCurrent`, and a `Household` read in a
social multiplier [inferred from the call sites; how often it happens is unknown, so the counters double as a census].

## Fix

The swap runs the same loop. A pair whose scoring throws stays in the map until it has thrown for two different actors,
or five times in all; then EA's removal runs. For the rest of the current search the pair is skipped anyway: the loop
moves on, and `mHasBeenScored` already holds it.

Records are kept per pair:
- capped at 2048, then cleared (counter 32852);
- cleared on world quit.

## Switch and counters

| switch | tuning | default |
|---|---|---|
| `scorethrowkeep` | `kScoreThrowKeep` | ON |

| slot | counter |
|---|---|
| 32848 | throws |
| 32849 | kept |
| 32850 | removed by the rule |
| 32851 | would (switch off: EA removed at once what the rule keeps) |
| 32852 | cap clears |

**Risk:** a pair that throws for every actor costs up to five throws instead of one before it goes. That is small and
bounded. The insane random pass has its own catch, handled in docs/3203.

## Proof plan

The forced repro uses a private `CommodityInteractionMap` (disposed afterwards) holding one object's pairs from the
active lot. It runs the keep loop with a scorer that throws for the first pair: one pass as actor A, then one as actor B.

| arm | expected |
|---|---|
| off | the pair leaves after A (`verdict: BROKEN`, would +1) |
| on | the pair stays after A and leaves after B (`verdict: FIXED`) |

The game's real maps are untouched. Not run in game yet.
