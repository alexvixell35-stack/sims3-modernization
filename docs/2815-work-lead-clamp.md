# 2815. workleadclamp: the go-to-work push stays inside EA's show-up-early window

2026-12-22, built from decompiled code, NOT RUN in game. Switch `workleadclamp` (tuning `kWorkLeadClamp`), **default ON**
(restores EA intent). Counters 30250-30252. Code `mods/ts3fixes/src/WorkLeadClamp.cs`, check `WorkLeadClampChecks.cs`,
forced repro `workleadclamp-force` (queue `tools/harness/queues/force-workleadclamp-1222.json`).

## 1. Bug [verified, decompiled Sims3GameplaySystems]

- Two hours before a shift, `Occupation.RegularWorkDayTwoHourBeforeStartAlarmHandler` (alarm at `StartTime - 2`) calls
  `Occupation.CreateGoToWorkHandle` for every Sim except a selectable one with a carpool. School has an inline twin of the
  same lead math in its own handler.
- `CreateGoToWorkHandle` sets the push alarm at `(StartTime - now) - AverageTimeToReachWork`, clamped at 0.
  `Career.AverageTimeToReachWork` is the mean of up to five recorded trips (`mHoursToReachWork`), with no cap. It is read
  only by these two lead computations.
- The push, `Career.RegularWorkDayGoToWorkHandle`, does one `InteractionQueue.Add(CreateWorkInteractionInstance())`. It
  ignores the result and never retries. `InteractionQueue.InsertInteraction` runs the interaction's Test at insert.
- `WorkInRabbitHole.Definition.Test` needs `IsAllowedToWork() || ShouldBeAtWork()`. `Occupation.IsAllowedToWork` needs
  `HoursUntilWork <= NumHoursEarlyCanShowUpForWork`: 2 h in the shipped tuning, 1 h in code.
- `Career.HoursUntilWork` returns the cached `mHoursUntilWork`. Only `Career.UpdateCareer` refreshes it, from
  `Autonomy.Update` via `CareerManager.UpdateCareers`. For a Sim that is not the active one, that update returns early
  unless a full sim-minute has passed.
- `AlarmManager.Simulate` fires a timer only once its time is strictly before "now". So a 0 h alarm fires on the next
  alarm pass.
- WorkInRabbitHole has no autonomy commodities (ITUN note: Sims never go to work autonomously). For a non-carpool Sim, this
  push is the only sender.

Effect, once the average reaches the window (2 h):

1. The push becomes a 0 h alarm set at `StartTime - 2 h` and fires one pass later.
2. The Test reads the hours-until-work from the Sim's last once-a-minute refresh. That refresh almost always lies before
   `StartTime - 2 h`, so the value is just above 2, and the Test fails.
3. Nothing is queued and nothing asks again, so the Sim misses the shift.
4. No arrival means no new trip sample, so the bad history stays until it ages out: up to four work days.

Whenever `CreateGoToWorkHandle` runs earlier than `StartTime - average`, the push lands before the window and fails every
time. The active Sim is refreshed every tick, so it usually passes the boundary case. NPCs and household Sims that are not
the active one usually fail it.

The fix ships ON because the code shows the miss deterministically outside that one-pass race. The forced repro removes
the race.

## 2. Fix

`Career.get_AverageTimeToReachWork` is swapped only when the switch is on at load. When EA's average is above
`NumHoursEarlyCanShowUpForWork - 5 sim-minutes`, the push lead is that cap instead. The 5 minutes cover the up-to-one-minute
staleness of the cached hours-until-work.

- No tuning value changes.
- EA's saved trip history is untouched, so there is no save change.
- A window of 5 minutes or less is left alone (0 for a plain Occupation).
- It applies to all Sims. This is an EA-intent fix: nothing is skipped, redirected or teleported, and no player order is
  touched.
- It covers the School twin through the same getter.
- With the runtime switch off, the hook only counts would-fix.

## 3. Repro and counters

Repro `workleadclamp-force`. Each arm uses one unused NPC with a day-shift rabbit-hole career. The step does this:

1. Moves the clock by whole hours to a work day 2-3 h before the start.
2. Refreshes `HoursUntilWork`.
3. Sets the trip history to five 3 h entries.
4. Calls EA's `CreateGoToWorkHandle`.
5. Watches until the on arm's push time + 15 sim-minutes.

Expected results:

- Off: no work interaction is seen and would 30250 goes up. Verdict BROKEN.
- On: the work interaction is queued and fixed 30251 goes up. Verdict FIXED.
- Errors 30252 stay 0.

`WorkLeadClampCheck("run")` checks the rule rows offline.

In normal play, 30250/30251 rise once per affected push. On a small world they stay 0.

## 4. Siblings, overlap, efficiency

- **Siblings:** the only other reader of `AverageTimeToReachWork` is School's inline lead, and it is covered by the same
  getter. `ActiveFireFighter` calls the same `CreateGoToWorkHandle` and is also covered. Leads, not fixed here: the push is
  one-shot (B1 `workpushretry`, docs/2816), and the trip sample leaves out the wait before the route (B2
  `worktripmeasure`, docs/2817).
- **Overlap:**
  - `worktripmeasure` (fix/worktripmeasure) hooks the same getter and carries its own copy of this cap. When both merge,
    fold them into one hook.
  - `gotoworkstale` (docs/574 §9) hooks the push method itself, not the lead.
  - `carpoolmisshh` (#931) covers the carpool case.
- **Efficiency:** none. The getter is a 5-entry mean and the lead math is constant work, so there is no clear waste.

Large or streamed worlds make long trips, and so this case, more likely. The fix has no world-size assumption.
