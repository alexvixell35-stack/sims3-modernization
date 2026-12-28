# 12599. An opportunity without its building (2026-12-29)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/OppGone.cs`, check in `OppGoneChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counter |
|---|---|---|
| `oppgone` | on | 120817 would (switch off) |
| | | 120818 ended without a building |
| | | 120819 errors |

## Cause

`Opportunity.Cleanup` (:2019) removes the hand-in choice with `(TargetObject as RabbitHole).RemoveTurnInAtRabbitHoleInteractionForSim(Actor)` and does not look whether there is a building.

After a trip `OpportunityManager.AddOpportunityFromTravel` puts an opportunity whose giver or target was not found on a waiting list (:3228, :3259). In the first case the target has not been looked up yet, so it is always empty. `UpdateOpportunities` (:2966) then does, for each entry: `OnTargetDeleted()`, and only afterwards `RemoveAt(0)`. With a building as target the first call throws, so the entry stays and it throws again at the next update.

`Autonomy.Update` calls `UpdateOpportunities` for every Sim that has a manager. What stands behind it is skipped each time: the Sim's other opportunities, thought balloons, map tags, `kSimHeartbeat` and the wish update. `OnTargetDeleted` also shows its message before it throws, so the message can come back each time.

`CancelAllOpportunities` has the same weak spot: one opportunity without its building ends the loop, and the rest stays.

501 of EA's opportunity rows have a building as target **[measured]**. How often a giver is missing after a trip was not measured.

## Fix

`OnTargetDeleted` and `OnCanceled`: with no building there is nothing to take off it, so EA's clean-up runs with the target type "none" and skips that step only; the type is put back afterwards. In `OnTargetDeleted` any other error is counted and no longer keeps the entry on the list. With a building everything runs as before.
