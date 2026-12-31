# 12621. Jobs in your other families (2026-12-31)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PlayedJobs.cs`, checks in `PlayedJobsChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters (would / kept / errors) |
|---|---|---|
| `playedjobs` | on | 121020-121022 |

## What happens

A Sim of the active family needs coworkers and a boss. EA looks for them at a new job (`Career.SetCoworkersAndBoss`: `Occupation.CheckCoworkers`, `Career.CheckBoss`). When the workplace has too few people it goes on:

1. a worker of another workplace of the same career, who is moved to this one;
2. any resident of the town without a job, who is hired;
3. a new household.

Steps 1 and 2 leave out the Sim's own household and the special ones, nothing else. A family the player plays in turns is a family like any other here: a parent who stays at home has a job when the player comes back, a Sim with a job works somewhere else. No message is shown. `PrivateEye.EnsureLawEnforcementWorkers` fills the police stations in the same way.

A long run on an old save showed four residents without a job hired within seconds of a change of family. They were not checked to be from a played family.

## The fix

While EA fills a workplace, a Sim of a household the player has played, and does not play now, turns the job down (`SimDescription.AcquireOccupation` answers false). EA's loops then draw the next candidate, and make a new household when nobody is left.

The list of played households is the one of the save clean-up (`PlayedHouseholds.cs`). A Sim who already works at the same place may still become a coworker or the boss: that changes nothing about the job.

Jobs given by story progression are not touched.
