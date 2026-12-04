# 966. Rabbit-hole careers and school: evidence census, what was built, open leads

2026-12-04. Scope: regular rabbit-hole careers and school as jobs (going to work, the work day, performance, promotion,
events and tones, opportunities, part-time, retirement, quitting, coworker and boss references). Static + existing run
logs; nothing here was run in game. Built: docs/962 (`carpoolmisshh`), docs/963 (`sureshotkeep`).

## 1. Evidence buckets (run logs to 2026-12-04)

| source | career rows | reading |
|---|---|---|
| script errors (docs/970 buckets, 1,195 runs, 11 buckets) | 0 with Career / Occupation / Opportunity / Carpool frames | careers do not throw in our runs; the bugs are silent state bugs |
| route-fail lines, interaction `GetInCarpool` | 733 lines in 241 logs | docs/962 |
| route-fail lines, `WorkInRabbitHole` ... `DestinationPortalLocked` | several hundred | EA's NPC spot probes, not the Sim's route (docs/627) |
| route-fail lines, `GoToOccupationJobLocation target Lot`, goal `Infinity` | about 100 lines, 15 logs, one Sim (Starlight Shores) | lead L1 (a job lot with no entrance point) |
| invariants `stuck: Work Until End of Shift`, in the rabbit hole | 155 rows | by design (the shift) |
| invariants `stuck: Work Until End of Shift` / `Attend School`, **standing outside**, 358-430 sim-min | 8 rows, 4 runs (2026-11-17/18, one save, household and NPC) | lead L2 |
| invariants `stuck: Work Until End of Shift`, NPC standing on a home lot, still 658-739 sim-min | 3 rows, 2 runs | lead L3 |
| invariants `dead_listener_target: Occupation.OnSimCompletedOccupationTask` | 5 runs | already `occtasklisten` (PR #912) |
| invariants `dead_listener_target: SteadyGigHook.OnJobMissed`, `PerformanceCareer.OnJobMissed` | 23 + 3 runs | `perfjobmissedlistener` (docs/654); the SteadyGig hook is our own listener: lead L4 |
| etderef `MedicalBeeper` / `LawEnforcementBeeper` held by the career | 11 + 10 runs | `careerbeeper` (PR #852) |
| stall-watch stacks in `OpportunityManager.Parse*`, `Career..ctor` | a few hundred samples | load-time parsing, not play |

## 2. Already fixed elsewhere (checked, not duplicated)

`spjobatwork` (a job taken while at work is dropped by the old job's deferred leave), `promoteshift`, `gotoworkstale`,
`leavejobdispose`, `oppdeadlisteners`, `uniformbackup`, `rabbitholedoor`, `rhexitunseen`, `rhentryrelax`,
`perfjobmissedlistener`, `careerskillnull`, deadrefs (coworkers, former boss), `occtasklisten` (#912), `careerbeeper`
(#852), situation exits (#917), kids and school waits (#927).

## 3. Leads (not built)

| id | lead | state |
|---|---|---|
| L1 | `GoToOccupationJobLocation.Run` sets `terrainInteraction.SetTargetPosition(mJob.Lot.GetEntraceTargetPoint())`; the logged goal is `Infinity`, so the entrance point of that job lot is invalid and the Sim replans without end | active-career jobs, outside this topic; needs the lot's entrance data |
| L2 | Sims in `WorkInRabbitHole` / `GoToSchoolInRabbitHole` standing at the rabbit hole lot past the end of the shift; same-save route fails `Replan ... NoDestinationSpecified` | 4 runs of one save, builds of 11-17/18; re-check on a current build before reading it as EA's |
| L3 | NPC `WorkInRabbitHole` head while standing on a residential lot for 11-12 sim-hours | 2 runs; could be the unseen placement of that date |
| L4 | `SteadyGigHook.OnJobMissed` listeners with a gone Sim (23 runs) | our hook; owner of `steadygigmiss` |
| L5 | `Occupation.RegularWorkDayTwoHourBeforeStartAlarmHandler` needs the Sim instantiated at start minus 2 h; a Sim created later that day gets no go-to-work alarm | NPCs only; effect on story pay not read |
| L6 | `CarpoolData.DoPickup`: `LotManager.GetLot(mStartLotId)` is dereferenced without a null test (a bulldozed home lot); a null `mCar` after `CreateCarAndDriver` ends silently, riders are not told | same family as docs/962 case B; no trigger seen |
| L7 | `DoCarpoolPickupAndDropoff.Run`: `Sim.ActiveActor.LotHome` with no active Sim throws and the riders are never asked | rare |
| L8 | `WorkInRabbitHole.BeforeEnteringRabbitHole`: `!IsAllowedToWork() && IsAllowedToWork()` is never true, so `WaitForWork` never runs | parked in docs/574 too; effect small (the loop in `InRabbitHole` waits instead) |
| L9 | `CareerSelectionModel.ShowCareerSelection`: `(value as Career).CloneCareerAtNewStartingLevel(...)` with University installed throws for an entry that is not a `Career`; it also writes `OwnerDescription` on the shared static career | EA callers pass rabbit-hole careers only; mod careers may not |
| L10 | `Occupation.DaysUntilWork` uses up a leave day on non-work mornings | parked in docs/574 |
| L11 | ProSports game-day, prom and field-trip buses share docs/962's hole (failed ride, no other push) | not regular work; each needs its own fallback |

## 4. Sibling rules added

- `tools/static/career-unsaved-ref.semgrep.yml` (docs/963 shape): 1 hit in 8,899 files, the fixed one.
- `tools/static/career-transport-gate.semgrep.yml` (docs/962 case B shape): 3 hits (docs/962 §6).
- Existing packs (`ea-script-logic`, `ea-gameplay-logic`, `ea-loop-logic` from post/loophunt-1204) over Careers,
  Opportunities and CarpoolManager: 25 hits in 169 files, all of kinds the earlier batches triaged (docs/555, docs/562,
  docs/574); the three `sleep-wait-no-exit` hits in `CareerSelectionModel` wait on a modal dialog and end with it.
