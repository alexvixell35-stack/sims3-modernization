# 12614. Garden visits with nothing to do (2026-12-30)

Status: proven in game 2026-12-30 (forced run solo-2292a). Source `mods/ts3fixes/src/GardenRest.cs`, checks in `GardenRestChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `gardenrest` | on | 120964 would, 120965 done, 120966 errors, 120967 visits without work, 120968 visits with work |

## What happens in EA's code

`GoToGarden` is one of the town-wide choices of a townsperson. Its test asks only whether there is a plant at home. `Run` brings the Sim home and calls `Lot.MakeSimDoSomethingAfterArrivingAtVenue`, which looks for an action that serves `TraitGreenThumb`. In the shipped tuning weeding, harvesting, reviving and disposing are not allowed for autonomous Sims. Watering is. So when the soil is wet nothing is found and the action ends at once.

The score comes from `GardeningMetaObject`: 300 times the share of wanted gardeners who are missing. Gardeners are counted by what they do at the moment (`Sim.NumSimsDoingGardening`). Someone who found nothing to do is not counted, so the wish stays as strong as before and the same Sim is picked again.

Measured in two runs of about a week in Sunset Valley [verified, game logs]: 721 and 902 such visits ended at once. For the 17 to 20 townspeople with a garden that was about a third of everything they did. One run had an older set of fixes and one had all open pull requests; neither touches this action. docs/580 called the short visit "by design", which is right for one visit, not for hundreds.

## The fix

After `Run`, a visit without work is one that left no other action in the Sim's queue. That Sim is not sent again for `MaxLength` hours of EA's own Garden row in the "Venues" table (4 hours, the longest a garden visit lasts). A visit that found work changes nothing. The rest is kept in memory only and is forgotten when the world is left.

Limit: a plant that dries out during the rest waits up to 4 hours.

## Result (2026-12-30, run solo-2292a)

Sunset Valley, simler90's core in the game, switch off then on in one load, no error of the fix.

| | Off | On |
|---|---|---|
| Visit to a garden where every plant is wet | ends at once, the same Sim may be sent again at once | ends at once, not sent again during the rest |
| Visit to a dry garden | the Sim waters and may be sent again | the Sim waters and may be sent again |

Real: EA's action in the Sims' queues, the walk home, the watering, EA's own test afterwards. Simulated: the test sets the water in the plants and gives the order to go home. Not tested: the end of the 4 hours, and how much a whole town gains.
