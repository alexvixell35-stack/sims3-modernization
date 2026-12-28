# 12573. The time traveller memory searches the whole town at every social (2026-12-28)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TravelerCheck.cs`, check in `TravelerCheckChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) |
|---|---|---|
| `travelercheck` | on | 120615 / 120616 / 120617 |

## Cause

The memory "Met the Time Traveller" (Into the Future) has the trigger `kSocialInteraction`, so `IsTimeTravellerFeedbackFunction` runs at every social interaction of a Sim who does not have it yet. It calls `CauseEffectService.IsTimeTravelerInUse`, which looks for the time traveller with `SimDescription.Find`: a walk over every household and every member. Only then it compares the ids of the time traveller and the other Sim.

Measured with the script sampler (5 samples a second, 5 minutes, new towns, evening): 4 of 1,499 samples in Bridgeport (about 0.3 % of all time), 0 of 1,498 in Sunset Valley. Few samples, so a rough number.

## Fix

The ids are compared first. If they differ the answer is no, as it is in EA's code after the search. The time traveller goes on to EA's test. Every other argument (no target Sim, no service) runs EA's test too.

## Test

`travelercheck-force`: EA's test runs for every Sim in town, ten rounds, with the time per call; each answer is compared with EA's rule. Control: one townsperson is set as the time traveller and put back; exactly one answer is yes.
