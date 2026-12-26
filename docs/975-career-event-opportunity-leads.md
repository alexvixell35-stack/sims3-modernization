# 975. Career events and career opportunities: what was checked, built and left

2026-12-04, branch post/cevent-1204. Scope: `CareerEventManager` and the `Career.Event*` classes, the per-career event
classes (Culinary, Political, SchoolHigh, Restaurant; Business sure-shot is docs/963), `OpportunityManager` /
`Opportunity` (requirements, setup object, timeouts, completion, cancel), `RewardsManager` career rewards. Static
(decompiled 1.67) + the shipped `Opportunities_*` / `CareerEvents` tables + existing run logs; nothing here was run in
game. Built: docs/969 (`ceventstale`), docs/972 (`schooloppkeep`).

## 1. Evidence from the run logs

`invariants.jsonl` of all runs: 0 rows naming an opportunity or a career event. Script errors with a career or
opportunity frame: 0 (docs/966). The test households rarely hold a job long enough to roll events, so this pass is
code- and data-first.

## 2. Ruled out with the shipped data

- **`NotWorkplace` / `Workplace` on a no-workplace occupation** (lead of docs/968 §4: `Opportunity.CheckRequirement`,
  `OpportunityManager.GetSetupObject` read `CareerLoc.Owner` with no null test). In the shipped tables the keys are on 9
  opportunities only: `AthleticCareer_BigGame` / `PlayGame` / `WinAGame`, `CulinaryCareer_BringBusiness` / `Report` /
  `UseExcellentIng`, `ScienceCareer_FixIt`, `SchoolGrade_Failing`, `EP1_CareerAthletic_GrandTour4`. All are `Career`
  type with `ChanceToGetOnPhone` 0, so they are offered only by the event table of a rabbit-hole career or a school,
  whose `CareerLoc` is set, and never through the phone list (which `GetRandomOpportunityForSim` also walks for a ghost
  hunter). `SchoolGrade_Failing` uses `OccupationOrSchool`, which is the school for a teen even with a self-employed
  job. Not reachable without modded opportunity data; not built.
- **`RewardsManager` `CareerRaise` / `CareerPromotion`** test `Actor.Occupation != null` and then use
  `Actor.OccupationAsCareer` (null for an active, self-employed or academic occupation). The reward types appear only
  in opportunities and events of rabbit-hole careers, and `Career.LeaveJobNow` cancels the Career opportunity before the
  Sim can hold another occupation. Not reachable; not built.
- Event rolls for a Sim who is not selectable or not at work: `RollForEvent` tests `IsSelectable`, both delegates test
  `IsAtWork` and the rabbit hole, `CancelAllActiveEvents` runs on loss of selectability. Sound, except docs/963 and 969.
- Opportunity alarms: there are none; timeouts are time stamps and listeners (`CheckTimeoutCondition`), removed in
  `RemoveAllIncompleteListeners` (the three it misses are `oppdeadlisteners`, docs/562).

## 3. Leads (not built)

| id | lead | why not built |
|---|---|---|
| L1 | `Career.EventEndOfDay` (Culinary `EventGetFood`, the meal brought home) is scheduled for the end of the shift, the moment `WorkInRabbitHole`'s stage ends and `FinishWorking` clears `IsAtWork`; the end-of-day handler (one sim-minute later, `SimClock.GetTicksToNext` adds 0.0167 h) then removes the alarm. Whether the event fires depends on which runs first that tick | a race that needs an in-game count (rolled vs. fired); a fix would change how often the meal arrives |
| L2 | `StayLateOpportunity.OnAdded` swaps the work stage only if the Sim is still in `WorkInRabbitHole`; otherwise the opportunity (timeout `WorkCanceled` only) stays until a work day is cancelled, and `kCareerOpportunity_StayedLate` can never fire on a normal day | needs the accept dialog to outlast the shift; no trigger seen |
| L3 | `CareerEventManager.mSelectedEvent` is unsaved and restored by `mSelectedEventGuid`; an event row with no `EventType` loses its selection on load while its alarm persists | save/load, out of scope |
| L4 | `RollForEvent` marks only the day's event alarm `AlarmWillYield`; the sure-shot alarm (and Business's `SetAnotherAlarm`) can open dialogs from a non-yielding alarm | effect not read (alarm thread blocked while the dialog is up) |
| L5 | ProSports game days, Political fundraisers, Music concerts, Law enforcement / Journalism / Medical career interactions, Film and the EP rabbit-hole careers' own interactions | not read in this pass |
| L6 | A teen's `SchoolGrade_*` opportunity blocks every job opportunity and the reverse (one `Career` slot): by design, the slot is shared | EA design |
