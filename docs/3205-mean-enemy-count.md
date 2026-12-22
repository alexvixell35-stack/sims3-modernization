# 3205: Mean-Spirited enemy count without the relationship copy (meanenemycount)

2026-12-22. Decompiled code only. Built, NOT RUN in game. Default ON. Counters 32856-32859 (block `fixes-32856`,
32860-32863 spare). Code: `mods/ts3fixes/src/MeanEnemyCount.cs`, check `MeanEnemyCountChecks.cs`, repro
`meanenemycount-force`, queue `tools/harness/queues/force-meanenemycount-1222.json`.

## Cause

`MoodManager.UpdateMoodLerp` calls `TraitFunctions.MeanTraitMoodPenaltyForEnemies` for every Mean-Spirited Sim on each
mood update. For the active Sim that is every sim tick, through the SimUpdate loop [verified, lead C6]. EA copies all of
the Sim's relationships into a new array (`Relationship.GetRelationships`: `Values.CopyTo` into a new
`Relationship[]`) and tests `AreEnemies` on each element [verified]. A long-played Sim has hundreds of relationships, so
this is a garbage array plus hundreds of LTR lookups per tick for a count that rarely changes.

## Fix

The swap walks `Relationship.sAllRelationships[desc].Values` in place. The count is the same; only the copy is gone. It
keeps the count per Sim for one sim-minute (`SimClock.CurrentTicks / 37`), on the sim thread only, and clears the memo
on world quit. The penalty is EA's `count * MeanTraitMoodPenaltyPerEnemy`, unchanged.

The only difference from EA: an enemy made or lost is reflected up to one sim-minute later. No tuning value is changed.

## Switch and counters

| switch | tuning | default |
|---|---|---|
| `meanenemycount` | `kMeanEnemyCount` | ON (performance beyond EA) |

| slot | counter |
|---|---|
| 32856 | memo answers |
| 32857 | in-place counts |
| 32858 | would (switch off) |
| 32859 | errors (EA's body runs) |

**Overlap:** MoodDrift (`BuffManager.UpdateBuffs`) and BuffFix (`fulfilledaxis`) do not touch this method.

## Proof plan

The forced repro uses the active Sim. It adds the Mean-Spirited trait for the call when missing and removes it again.
It makes 200 calls, timed, and checks them against EA's count over a copied array.

| arm | expected |
|---|---|
| off | `same answer True ... verdict: BROKEN` (would +200) |
| on | `same answer True ... verdict: FIXED` (1 count, 199 memo answers) with lower us |

Not run in game yet.
