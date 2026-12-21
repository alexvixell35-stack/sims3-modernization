# 968 Active careers: calling in sick with no workplace (sickdaynolochh), and the hunt's leads

2026-12-04, branch post/acareer-1204. Decompiled gameplay code + run logs. Built, default off, **built from code, not yet
run in game**. Offline self-check `node tools/selftest/sickdaynoloc/run.ts`.

## 1. Evidence from the run logs

Bucketed `ts3native*.log`, `invariants.jsonl`, `report.txt`, `xcpt*` of 1,241 phase and 1,262 auto runs for
ActiveCareer / Occupation / Job / Gig / Firefighter / GhostHunter / PrivateEye / Stylist / InteriorDesigner frames.

| Bucket | Runs | Verdict |
|---|---|---|
| `dead_listener_target` `Occupation.OnSimCompletedOccupationTask` (n 1-9) | 5 | EA nulls `mTaskEventListener` and keeps the listener; already fixed on post/robust-1204 (`occtasklistenhh`), not repeated here |
| `dead_listener_target` `PerformanceCareer.OnJobMissed` / `SteadyGigHook.OnJobMissed` (same method under our swap) | 3 / 23 | `perfjobmissedlistener` (docs/654, ON) |
| stuck / route_still rows (726) with an active-career job interaction | 0 | the top rows (Work Until End of Shift 165, Watch Door 111, Performance 17, Perform For Tips 12) are rabbit-hole and role jobs (docs/613) |
| script errors with an active-career frame | 0 | the frames seen are startup parsing and stall-watch samples |
| call in sick / fake sick day lines | 0 | no test household phoned in sick; the bug below is from code only |

The test households hold almost no active careers, so this pass is code-first.

## 2. The bug

[verified, decompiled] `Occupation.CareerLoc` returns null in the base class; only `Career` and `AcademicCareer` override
it. `ActiveCareer` keeps `IsEligibleForUnpaidTimeOff` = true (only `SkillBasedCareer` and `AcademicCareer` turn it off),
so `Phone.CallToTakeUnpaidTimeOff` offers "call in sick" and the fake sick day to a firefighter, ghost hunter,
investigator, stylist, architectural designer, daycare owner, lifeguard or performer 0-4 h before work. Three sites then
read `CareerLoc.Owner` with no null test:

1. `CallToTakeUnpaidTimeOff.OnCallFinished`: after `TakePaidTimeOff(1)`, `TimesCalledInSick++` and
   `IsFakeSickDay = true`, the thumbnail read throws. No approval notice, `CalledInSick` stays false, `kCallInSick` is
   not sent, the call ends in a script error.
2. `Occupation.RegularWorkDayEndAlarmHandler`: when the caught roll hits, the thumbnail read throws before
   `mIsFakeSickDay` is cleared. The flag then stays for good, the roll repeats every work day, and each hit skips the
   rest of the handler: `kOccupationEndOfWorkDay`, the anniversary, and `ActiveCareer`'s own tail (assessed-Sims reset,
   perfect-day bonus, `ClearCurrentJobLocationIfNecessary`).
3. `RabbitHole.RabbitHoleInteraction.BeforeExitRabbitHoleAndRouteAway`: `occupation.IsFakeSickDay &&
   occupation.CareerLoc.Owner == Target` throws on every rabbit-hole exit of that Sim while the flag is set, which after
   (2) can be for the rest of the save.

## 3. The fix: `sickdaynolochh`

`mods/ts3fixes/src/SickDayNoLoc.cs`, rules in `SickDayNoLocCore.cs`, tuning `kSickDayNoLocHh` (default False). Both hooks
are installed only when the switch is True in the package.

- `OnCallFinished` hook: for a no-workplace occupation the hook runs EA's sick branch in EA's order, with the boss
  thumbnail when there is a boss and none otherwise. A fake sick day is recorded in a table of our own instead of EA's
  flag, so site 3 cannot throw. "Left home" follows EA: community lot at the call, `kWentOut` afterwards.
- `RegularWorkDayEndAlarmHandler` hook: before EA's body, a pending fake sick day (ours, or EA's flag left by a vanilla
  call) gets EA's caught roll with EA's tunables, notice and performance change; EA's flag is cleared so EA's body skips
  its own roll and runs to its end.
- World load: EA's flag on a no-workplace occupation of the active household is moved to our table, which ends site 3 in
  a save where the vanilla call already ran.

Scope: only a Sim that phoned in sick (a player order, finished as ordered). Rabbit-hole careers, school and unpaid time
off run EA's code unchanged. The table is not saved: after a reload that day's caught roll is dropped.

Counters 6960-6965: calls finished by the hook / of those fake / day ends handled / caught / EA flags moved at world
load / errors (6966-6999 spare). Agent `patches` reports `sickdaynolochh_*`. Check `Ts3Fixes.Fixes.SickDayNoLocCheck`
(`run`: rules, handles, live hooks; `result`: counters).

To prove in game: a household firefighter or stylist, 0-4 h before the shift, Phone > Call in sick (needs Germy /
Nauseous / Allergy Haze) or the fake sick day; off = script error at the end of the call, on = approval notice and
6960 +1; then a rabbit-hole visit the same day (off = error on exit) and the work-day end (6962 +1).

Would counters (with the switch off at run time): 26300 a sick / fake call that EA's body throws on, 26301 a work-day end
with a pending fake day of a no-workplace occupation (`sickdaynolochh_would`, `sickdaynolochh_dayend_would`). `result`
logs `sickdaynolochh result (switch on|off): would 26300=.., fixed 6960=.., errors 6965=..`.
Forced repro (2026-12-21): `sickdaynoloc-force`, queue `tools/harness/queues/force-pr930-1221.json`, agent step
`sickdaynoloc_force`. It puts a household Sim in an active career and calls EA's fake-sick-day OnCallFinished once per arm:
off = NullReferenceException (would), on = call finished (fixed). The day end is not forced (EA's roll is random).
Built from code, not yet run in game.

## 4. Siblings

Rule `tools/static/semgrep-acareer/careerloc-no-null.yml` (`<x>.CareerLoc.<member>` with no null test), run over the
decompiled gameplay, objects, store and UI code and `mods/`: 45 hits.

| Hits | Site | Verdict |
|---|---|---|
| 22 | `Career`, `ProSports`, `School`, `LawEnforcement`, `Astronomer`, `Medical`, `Criminal`, `CareerEventManager` | safe: the receiver is a `Career` |
| 3 | `Phone` 5287, `Occupation` 3227, `RabbitHole` 548 | the bug of section 2; fixed (1, 2) and made unreachable (3) |
| 5 | `Opportunity.CheckRequirement` (`WorldHasRabbitHoleType` + `NotWorkplace`), `OpportunityManager.GetSetupObject` (`Workplace` / `NotWorkplace`) | **lead**: throws for a Sim in a no-workplace occupation; which opportunities carry these keys was not read (opportunity data not extracted) |
| 2 | `Occupation.ScheduleCarpoolDebug` | debug cheat only; the real `ScheduleCarpool` uses `CarpoolLotEndLocation` |
| 2 | `Occupation` 3250, 3296 | safe: behind `OccupationType.Rabbithole` / the firefighter early return |
| 9 | `Restaurant`, `Stadium`, `RabbitHole` 2456 / 3290, `AgeUp`, `AgeUpNpcSituation`, `TraitFunctions`, `Teleporter`, `CarOwnable` | safe: `OccupationAsCareer`, a Film guid test, a `Career`-only caller, or `School` |
| 1 | `StoryHandlers` | not checked (story text) |
| 1 | our `LeaveJobDispose.cs` | safe: null-tested in an `||` chain the rule does not follow |

## 5. Leads, not built

| Where | Finding | Why not built |
|---|---|---|
| `Occupation.CreateJobsForRandomCustomers` | `mLastTimeRandomJobsWereSpawned` is stamped before any job exists; ten failed tries (cooldowns, no candidate lot) or `OkayToSpawnJob` turning false still start `RandomJobCooldownTime`: a candidate for "the job list never refreshes" | may be EA's design; needs the per-level cooldown values and a game run |
| `GoToOccupationJobLocation.Run` | for a terrain trip the job becomes the current job location before the push; a failed push returns false and leaves `mCurrentJobLocation` set on a job with no tasks | effect unclear from code alone |
| `GoToOccupationJobLocation.GetIconKey` | dereferences `mJob`, null when `Init` found no visible job on the lot | no log hit |
| `Job.DoShowJobAvailableTNS`, `InteriorDesigner.Renovation` accepted notice | `.Closed +=` on a notification that is null while the tutorial runs | tutorial only |
| `Job.OnJobTimeout` | extends by `kTemporaryTimeoutIncreaseForJob` for as long as the owner stands on the job lot | by design; `fireleftover` (docs/862) covers the firefighter case |
| `PrivateEyeInteractions` `PostPushWait` | `while (Target.RoutingComponent.IsRouting) Sleep(0)` with no destroyed test | CodeQL SleepLoopNoExit hit, no log hit |
| `DrillHole.EscapeFromDrillHole` | a hidden convict loops on `CanTravelTo()` with no exit while the hole stays busy | NPC only, no log hit |
| `FireFightingJob.SetupTask` (TrappedSims / TrappedRubble) | `SetPosition` after `Sleep(0)` with no destroyed test of the Sim | no log hit |
