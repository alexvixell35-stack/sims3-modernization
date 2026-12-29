# 12599. An opportunity without its building (2026-12-29)

Status: proven in game 2026-12-29 (forced run solo-2256a). Source `mods/ts3fixes/src/OppGone.cs`, check in `OppGoneChecks.cs`. No tuning file changes, nothing new in a save.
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

## Result (solo-2256a, Bridgeport, simler90's core)

One of EA's opportunities with a hand-in building was put on EA's list without its building.

| | off | on |
|---|---|---|
| `UpdateOpportunities` called 3 times: threw | 3 | 0 |
| entries left on the list | 1 | 0 |
| cancelled without a building | threw | ok |
| with a real building, hand-in choices before / added / after cancel | 0 / 1 / 0 | 0 / 1 / 0 |
| errors | 0 | 0 |

Not tested: a real trip.
