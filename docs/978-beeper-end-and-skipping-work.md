# 978. Pager call-out end cancels the Sim's action; skipping-work alarm of a left job

2026-12-04, branch post/career2-1204. `beeperend`, `beeperendhh`, `skipworkstale` (`mods/ts3fixes/src/Career2.cs`,
rules in `Career2Core.cs`, default off, hooks installed only when the package turns the switch on).
Proof status: **built from code, not yet run in game.** Rules checked offline (`node tools/selftest/career2/run.ts`).

## 1. The bug [verified, decompiled 1.67]

Doctors (Medical) and police (LawEnforcement) carry a beeper. `BeeperEventHandler` opens a call-out outside work
hours: it sets `mIsSpecialWorkTime`, pushes `WorkInRabbitHole` and adds two Sim-owned alarms, `HourAfterBeeperEventHandler`
(+1 h) and `EndOfBeeperEventHandler` (+`kBeeperDuration` / `kHoursToWorkWhenPaged`). The end handler:

    mIsSpecialWorkTime = false; mPunishForMissingWork = false;      (Medical first rolls the next page)
    if (!IsAllowedToWork()) OwnerDescription.CreatedSim.AddExitReason(ExitReason.CanceledByScript);

The exit reason is meant to end the call-out's work interaction. It is added to the Sim with no test of what the Sim
is doing (`Sim.AddExitReason` sets the Sim's own flag). Outside regular hours `IsAllowedToWork()` is false as soon as
the flag is cleared, so:

- a Sim that ignored the page, or went and left early, has its current interaction cancelled at the end of the
  window: a meal, sleep, a player order;
- a Sim that left the job during the call-out (quit, fired, retired) gets the same from the old career object, also
  when it is at work in a new job;
- the handler dereferences `CreatedSim` unguarded.

EA's two other sites that add this exit reason for work test first: `Career.LeaveJob` and `Career.SetLevel` both
require `CreatedSim.CurrentInteraction is WorkInRabbitHole`.

## 2. The fix

`BeMedHook` / `BeLawHook` replace the two `EndOfBeeperEventHandler` bodies. `BeeperEndCore.End(scope, hasSim, held,
inWork)`:

- the career is still the Sim's occupation and the Sim's current interaction is `WorkInRabbitHole`: EA's body, unchanged;
- otherwise, with the switch that covers the Sim on (`beeperend` other Sims, `beeperendhh` household): the two flags
  are cleared as EA does, Medical's next page is rolled when the job is still held, and no exit reason is added;
- switch off: counted, EA's body.

No chance, pay, performance or timing changes; a Sim working the call-out is sent home exactly as before. A queued
`WorkInRabbitHole` that has not started is left to EA's own `IsAllowedToWork` tests.

Counters: 7080 withheld (other Sims), 7081 withheld (household), 7082 would (off), 7083 EA's body run, 7084 errors,
7085 of the withheld: job no longer held. Check: `Ts3Fixes.Fixes.BeeperEndCheck run|census|result` (census: pager
careers in the world, those in a call-out now, and of them those not in the work interaction).

## 3. To verify in game

A household doctor who has the beeper, off shift, page fires (wait, or force `BeeperEventHandler`), cancel
the pushed work interaction, queue a long interaction (sleep). Off: the interaction ends at the end of the window
(7082 +1). On (`beeperendhh`): it continues (7081 +1). Control: answer the page and stay; the Sim leaves the rabbit
hole at the end of the window either way (7083 +1).

## 4. skipworkstale: the skipping-work alarm of a left job [verified, decompiled 1.67]

`Career.RegularWorkDayStartAlarmHandler` calls `SetUpSkippingWorkAlarm` for a household Sim's school or part-time job:
a Sim-owned alarm due `kSimMinutesToConsiderSkippingWork` (30) later. `SkippingWorkCallback` sends `kSkippingWork`
when `IsMissingWork()` (`ShouldBeAtWork() && !IsSimGoingToWork() && !IsAtWork`). `Career.LeaveJobNow` does not remove
the alarm, and none of the three tests asks whether the job is still held: the level and hours of the old career
object stay. A teen who quits or loses the part-time job in the first half hour of a shift, or a child or teen taken
out of a school then, is reported as skipping: `Punishment.OnSimMissedWork` adds MissingWork / MissingSchool trouble
points (grounding follows from those), `SleepDreamManager` rolls the skipping-school dream.

Fix: `SkwHook` on `Career.SkippingWorkCallback`. `SkipWorkStaleCore.Fire(on, hasOwner, held)`: a career that is still
the Sim's occupation or school runs EA's body; otherwise the alarm is dropped and its handle cleared (EA's last
line). Counters 7090 dropped, 7091 would, 7092 errors. Check: `SkipWorkStaleCheck run|result`.
To verify in game: a teen with a part-time job, quit by phone within 30 sim-minutes after the shift starts while not
at work; off: 7091 +1 and trouble points rise; on: 7090 +1, no points.

## 5. Siblings

Rule `owner-exit-reason-no-interaction-test` in `tools/static/career2-siblings.semgrep.yml`: 25 hits in 8,134 files,
the two handlers above are the only job callbacks (docs/976 section 7). The stale-alarm shape of section 4 is the
`handle-outlives-owner-scan.py` list of docs/976 section 3.
