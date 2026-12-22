# 4800: Daily perfect-job XP only when the day was perfect (`perfectdayxp`)

2026-12-22. Built from decompiled code and the shipped tuning. NOT RUN in game. Switch `perfectdayxp` (tuning `kPerfectDayXp`), default ON because it restores EA's intended behavior. Counters 42400-42405 (42406-42409 spare). Code: `mods/ts3fixes/src/PerfectDayXp.cs`, check `PerfectDayXpChecks.cs`.

## Cause

- [verified, decompiled `ActiveCareer`] `RegularWorkDayEndAlarmHandler` calls `base.RegularWorkDayEndAlarmHandler()` first, then tests `NumActiveJobs == 0 && UsesJobTracker` and calls `UpdateXp(DailyPerfectJobBonusExperience)` plus the headline effect.
- [verified, decompiled `Occupation`, `Job`] The base day end runs `MakeJobMapTagsInvisible`, which calls `Job.FinishDayAtWork` (`MapTagEnabled = false`) on every job. `NumActiveJobs` counts the jobs whose `MapTagEnabled` is true, so EA's test always sees 0. Only `ActiveFireFighter` overrides the count, and it is not a job-tracker career.
- [verified, shipped tuning] `Daily_Perfect_Job_Bonus_XP` is 50 for the Stylist levels and 25 at Architect level 10. A stylist who skips every makeover still gets the bonus every work day.
- [verified] `OwnerUnselectableCleanup` (from `OnOwnerBecameUnselectable`, a household switch away from the Sim; also Daycare's path) calls the same handler at whatever hour it is. Each switch away grants the bonus and the headline again.

[inferred] EA meant a bonus for a day on which every offered job was done: the test is named and tuned as a "perfect job" bonus, and the order of the two calls makes it unreachable as written.

## Fix

- The "no job left" count is read before EA's day end hides the jobs.
- The bonus also needs a job finished since the Sim's last day end (`Job.OnCompletion`, within the last 24 sim-hours). For a shift that began before the current load, EA's own `MoneyEarnedDuringWorkDay > 0` stands in (it is saved, and reset by every day end). A day with no job offered or done earns nothing.
- The household-switch path never grants it; the real day-end alarm does when the Sim is played again.
- How: when the bonus is not earned, the one `NumActiveJobs` read right after EA's `Occupation` day end (EA's bonus test) answers 1, so EA's own branch skips `UpdateXp` and the headline. Everything else in EA's day end (pay for time off, events, the fake-sick roll, the Stylist retry alarm, job location cleanup) runs unchanged. Every other read of `NumActiveJobs` (career panel, job tracker) is EA's.
- No EA tuning value changes; the amount is EA's. Applies to all Sims (an EA bug fix, no teleport, skip or save change). The five hooks go in only when the switch is on at load.
- Behaviour change, stated plainly: job-tracker careers level a little slower, as EA tuned them; the bonus now rewards finishing the day's jobs.
- Known edge: in the fallback case (shift began before the load, no completion seen this session) the weekly stipend, if it falls in that shift, also counts as money earned.

## Proof status

Forced repro `perfectdayxp-force`, queue `tools/harness/queues/force-perfectdayxp-1222.json` (Baseline-BP-Spring). Built 2026-12-22 from code, not yet run in game. The agent step `perfectdayxp_force` has an NPC adult with no job join EA's Stylist career, runs EA's day end with no job done, reads the XP, then quits the career. Off: the XP rises by the level's bonus, 42400 (would) +1. On: no XP, 42401 (fixed) +1, 42402 (errors) 0. `PerfectDayXpCheck run` checks the earned rule offline (jobs left, switch path, completion this shift, before-load fallback).

## Overlap

None found in the repo. NRaas and simler90 code not consulted.
