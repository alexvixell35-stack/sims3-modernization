# 2813. A child or teen whose recital is done is left at school (recitalbus, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `recitalbus` (tuning `kRecitalBus`), default ON because it restores
EA's intended behavior (an EA bug fix; it covers household Sims by design: the school bus only carries the active
household). Source `mods/ts3fixes/src/RecitalBus.cs`, check `Fixes.RecitalBusCheck run|result`, forced repro
`recitalbus-force` (queue `tools/harness/queues/force-recitalbus-1222.json`).

**Gameplay change, stated plainly:** after the Scouts or Ballet graduation (child) or the teen recital, the Sim rides
the school bus home on the former activity days, and a finished activity no longer blocks a teen's part-time job.

## What EA's code does

- [verified, `AfterschoolActivity.GiveActivityRecitalReward`] the reward only records the type as completed
  (`AddCompletedRecitalType`; the teen recital records every teen activity and sets
  `HasCompletedTeenAfterschoolActivityRecital`). The activity stays in `School.AfterschoolActivities` until the player
  quits it.
- [verified, `GoToSchoolInRabbitHole.GetAfterschoolActivity`] `hasAfterschoolActivity = today != null &&
  !HasCompletedRecitalForType(...)`: a completed activity counts as none, so the Sim leaves at the bell and
  `AfterExitingRabbitHole` does not push the after-activity `MakeSimGoHome`.
- [verified, `School.PickUpYoungsters`, used by `SchoolElementary` / `SchoolHigh.PickUpChildren`] a Sim without a car is
  left off the rider list when `HasAfterschoolActivityOnDays(sim, today)`, which reads the raw list.
- [verified, `AfterschoolActivity.DoesJobConflictWithActivities`, used by `GetJobInRabbitHole` for teens] loops over
  the raw list as well.

In play: on each former activity day the Sim comes out at the bell, the bus leaves without them and nothing sends them
home; they idle at school until autonomy or the player acts, until age-up or a manual quit. A teen who did the recital
cannot take a part-time job whose days overlap the finished activity.

## Fix

- `PickUpYoungsters` is wrapped (a depth counter); inside it `HasAfterschoolActivityOnDays` answers false when every
  activity on those days has its recital done (EA's `HasCompletedRecitalForType`). Outside the bus pick the method is
  unchanged. EA's swap audit lists a yield path below `PickUpYoungsters` (the car branch's `CreateInstance`); a caller
  that runs during such a yield gets the completed-aware answer too, which is the same correction.
- `DoesJobConflictWithActivities`: when EA says "conflict", EA's own day and hour test is repeated without the
  completed activities; if only completed ones conflicted, the answer is "no conflict".
- Hooks only when the switch is on at load; flipped off at run time EA's answer stays and the case counts as "would".

## Siblings (triaged)

Raw `HasAfterschoolActivityOnDays` callers:
- `School.PickUpYoungsters`: the bug, fixed.
- `AfterschoolActivity.MeetsCommonAfterschoolActivityRequirements` (sign-up "DayConflict"): not reachable with a
  finished activity in a way that matters: a child is still refused by `AlreadyHasChildActivity`, a teen by
  `HasCompletedTeenAfterschoolActivityRecital`. Not changed.
- `SchoolRabbitHole` sign-up guard: same reasoning; left alone so a second activity is never added on the same days.
- Text only (leads, not fixed): `School.GetHoursUntilWorkString` status line, the `GoToSchoolInRabbitHole` greyed
  tooltip, `AfterschoolActivity.IsDuringActivityTime` (HUD). They show "after-school activity" for a finished one.
- `IsCurrentlyInAfterschoolActivity`: no caller.
- `DoesJobConflictWithActivities`: same bug, fixed under this switch.

## Efficiency

`PickUpYoungsters` runs once per school day per school; the job test runs per job offer. Nothing to save. No
efficiency switch.

## Counters

| slot | meaning |
|---|---|
| 30230 | would: a finished activity kept a Sim off the bus or blocked a job, runtime switch off |
| 30231 | fixed: rider kept / job allowed |
| 30232 | errors |
| 30233 | spare (30234-30239 spare too) |

## Forced repro

`recitalbus-force` (agent step `recitalbus_force`, `ForceRecitalBusHandlers.cs`). Job part (always): a teen (NPC first)
gets a teen activity whose days and hours overlap a career's first level, its recital is marked done, EA's
`DoesJobConflictWithActivities` is called. Bus part (when the active household has a child or teen with a school and no
car): that Sim gets an activity meeting today, recital done, EA's `PickUpYoungsters` is called on its school. All
activity lists, completed lists and visit fields are put back. Off: job refused (rider left), would up, verdict BROKEN.
On: job allowed (rider in), fixed up, verdict FIXED. Errors 0. Not run yet.
