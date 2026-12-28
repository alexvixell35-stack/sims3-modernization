# 12573. The time traveller memory searches the whole town at every social (2026-12-28)

Status: proven in game (2026-12-28, `travelercheck-force`, new Sunset Valley game, 71 Sims): one test 3,712.5 us off, 0.8 us on; 0 wrong answers in 781; controls OK, errors 0. Source `mods/ts3fixes/src/TravelerCheck.cs`, check in `TravelerCheckChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) |
|---|---|---|
| `travelercheck` | on | 120615 / 120616 / 120617 |

## Cause

The memory "Met the Time Traveller" (Into the Future) has the trigger `kSocialInteraction`, so `IsTimeTravellerFeedbackFunction` runs at every social interaction of a Sim who does not have it yet. It calls `CauseEffectService.IsTimeTravelerInUse`, which looks for the time traveller with `SimDescription.Find`. Until he has come for the first time his id is 0. EA still walks every household for the id 0, finds nobody, and then asks the world for every urnstone.

Measured in new Sunset Valley games (forced repro, 700 calls): 657, 1,096 and 4,008 us for one test, on the Sim thread [measured, three runs]. The script sampler (5 samples a second, 5 minutes) saw it in 4 of 1,499 samples in Bridgeport and 0 of 1,498 in Sunset Valley.

## Fix

For the id 0 the answer is no without a search. With any other id EA's code runs. `IsTimeTravellerFeedbackFunction` itself cannot be swapped: the wish tables bind it before this mod loads ("already compiled", seen in game).

Not covered: after the time traveller's first visit the search runs again, and finds him in the household walk. `simdescindex` (docs/359) is the general fix for that.

## Test

`travelercheck-force` (new town, the time traveller has not come yet): the memory's test runs for every Sim in town, ten rounds, with the time per call; each answer is compared with the rule "in use and the same id". Control: one townsperson is set as the time traveller and put back; exactly one answer is yes and EA's code ran for all.
