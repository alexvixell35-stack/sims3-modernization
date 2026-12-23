# 976. Career bug shapes swept over all gameplay code: rules, hits, what was built, leads

2026-12-04, branch post/career2-1204. Follows docs/962, 963, 966, 968, 969, 972, 975 (career fixes of PRs #930, #931,
#933). Scope: the bug shapes of those fixes, generalised and run over all decompiled gameplay code (school,
university, roles, part-time jobs, services, Celebrity, active careers, situations, objects, store) and `mods/`, plus
the career-specific code docs/975 L5 left unread (ProSports, Political, Music, LawEnforcement, Journalism, Medical,
Film, Education, Criminal, Science, Astronomer and their rabbit holes). Static only (decompiled 1.67 + the run-log
buckets of docs/966 and docs/970); nothing here was run in game.
Built: docs/978 (`beeperend`, `beeperendhh`, `skipworkstale`), docs/979 (`medalarmnull`).

## 1. Rules

`tools/static/career2-siblings.semgrep.yml` (run: `semgrep --config tools/static/career2-siblings.semgrep.yml <dir>
--include '*.cs'`, add `--no-git-ignore` for a git-ignored decompile) and `tools/static/handle-outlives-owner-scan.py
<dir>...`. 8,134 files scanned (gameplay systems, gameplay objects, store objects).

| rule | shape (source fix) | hits | read as |
|---|---|---|---|
| `handle-outlives-owner-scan.py` kind `never` | an `AlarmHandle` / `EventListener` field set from `AddAlarm*` / `AddListener` and never passed to a remove call in its file (docs/969) | 137 (96 alarms, 41 listeners) | 30 in career, school, role, service, celebrity, situation and opportunity files; section 3 |
| same, kind `not-in-teardown` | removed somewhere, but not in a teardown method of the file (`LeaveJobNow`, `Cleanup`, `Dispose`, ...) | 239 | most are removed through a helper the teardown calls (the scan does not follow calls); 39 in the areas above, section 3 |
| `typed-owner-view-no-null` | `x.OccupationAsCareer.m`, `OccupationAs*Career`, `School`, `AssignedRole`, `RetiredCareer` with no null test in reach (docs/968) | 202 | section 4 |
| `shared-slot-cleared-no-owner-test` | `AssignedRole = null`, `RemoveSimFromRole`, `CancelOpportunityByCategory`, `CancelAllOpportunities` with no test of what the slot holds (docs/972) | 13 | section 5 |
| `arrival-gates-everything` | everything behind a car / bus / walk arriving, no else branch (docs/962) | 10 | section 6 |
| `owner-exit-reason-no-interaction-test` | a callback adds an exit reason to "the owner Sim" with no test of its current interaction (new, docs/978) | 25 | 2 fixed (docs/978), 1 false positive (`Career.LeaveJob` tests in an `&&` chain), rest section 7 |
| `teardown-derefs-created-sim` | a teardown method dereferences the owner's Sim object with no null test (new, docs/979) | 1 | fixed (docs/979) |
| the four earlier rule files, re-run over the same tree plus UI | docs/962, 963, 968, 969, 972 | 1 / 3 / 43 / 4 + 1 | the same hits their docs list; no new sibling |

`mods/`: 9 hits (8 `typed-owner-view-no-null`, 1 `owner-exit-reason`), all read: guarded by a test the rule does not
follow, inside a `try`, or (`Batch582dLogic.cs` `SdRun`) a copy of EA's own read of the proprietor's role, kept as EA
has it. `handle-outlives-owner-scan.py mods/`: 0.

## 2. Built

| switch | doc | bug | proof |
|---|---|---|---|
| `beeperend`, `beeperendhh` | docs/978 | the end of a Medical / LawEnforcement pager call-out cancels whatever the Sim is doing | built from code, not yet run in game; rule offline in `tools/selftest/career2` |
| `skipworkstale` | docs/978 section 4 | the skipping-work alarm of a left school or part-time job reports the Sim as skipping | same |
| `medalarmnull` | docs/979 | `Medical.RemoveLotAlarm` throws for a Sim with no Sim object when the stale handle is set | same |

## 3. Alarms and listeners that outlive their owner (leads, not built)

Read by hand only where the callback could act on a Sim; the rest are listed by the scan.

| where | finding | why not built |
|---|---|---|
| `AcademicCareer.mFirstClassWarningAlarm` | Sim-owned, removed only when the next day's courses are made; `LeaveJobNow` leaves it, so a Sim who left university can still get the "first class soon" notice | a notice only; the Sim usually leaves the world with the term |
| `PrivateEye.mOpportunitiesAlarmHandle` | not removed in `LeaveJobNow`; the callback tests `Occupation is PrivateEye` and EA reuses the quit career object (`CareerManager.QuitCareers`), so no second chain starts | safe as written |
| `Astronomer.mTravelToSimulonVCoolDownAlarm` | global alarm with a null owner, never removed; fires `EnableTravelToSimulonV` on a career that may have been left | sets a flag on the old object; no effect seen |
| `AcademicCareer` course `mRabbitHoleDisposed`, `Job.mRabbitHoleDisposed`, `Stylist.mObjectDisposed` | listeners removed only in `ShutDown` | owned by docs/990 (dead-listener owners) |
| `Medical.mNewLotListener` | set only when the Sim object exists at import or level change; a doctor loaded without a Sim object gets no emergency listener until the next level change | save/load timing, out of scope |
| `BabysitterSituationBase.mCheckForChildAlarm`, `ButlerSituation.mPayButlerAlarm` | removed in `EndService` only, not in the situation's `CleanUp`; both are owned by the worker Sim, so they end with it | no path seen where the worker outlives the situation |
| `PoliceSituation.FightBurglar.mDelayAlarm`, `PerformerSituation.FinishedAlarm`, `CelebrityManager.mPaparazziCallOverAlarmHandle`, `OrientationSituation.mOrientationAlarm` | never removed in their file | not read (one-minute or daily alarms with an owner object) |
| `Career.mCheckForSkippingWorkAlarm` | docs/978 section 4 | built |

## 4. Typed owner views read with no null test (202 hits)

By receiver: 128 are inside the career's own interactions and tones (`Actor.OccupationAsPerformanceCareer` in a
performance interaction, `Actor.OccupationAsAcademicCareer` in a course), whose definitions test the career; 31 sit
behind `HasActiveRole`, a type test or an early return the rule does not follow; `Motive.cs` 1148 is the known
`ea-academic-multiplier-ioor` bucket (docs/970). Leads from the rest:

| where | finding | state |
|---|---|---|
| `Phone.CallCheckUpOnWork.OnCallFinished` | `Actor.OccupationAsCareer.WorkaholicInteractionLocked = false` after the call; the test ran before it. Throws if the job is lost during the call | narrow window; lead |
| `Occupation.ShowOccupationTNS(text, sim, isSchool: true, ...)`, `CarpoolData.TryShowTNS` | `sim.School.CareerIconColored`; both callers are school paths | safe today |
| `SocialCallback.JobPromotion`, `OnSellAlbumAccept`, `CancelSteadyGig`, `OnGoToSchoolAccepted`, `OnDoYourHomeworkAccepted` | social callbacks read the career or school that the social's test saw at the start | lead: a job or school lost during the social throws in the callback |
| `GoToSchoolInRabbitHole.InRabbitHole` (6 reads), `RabbitHole` 376 | `Actor.School.*` in the school day loop; a child removed from school while inside (boarding school enrolment, age-up) throws | lead; no log hit (docs/970 has no school frame) |
| `CityHall.Celebrate.Run` (celebration of a great success; found with the L5 read) | `guestOfHonor.CreatedSim.LotCurrent` in the wait loop: every waiting Sim throws when the guest of honour has no Sim object (died, left the world) | lead; needs a body swap of a private nested interaction |
| `Stadium` / `Theatre` review interactions | `(Actor.Occupation as Journalism).RabbitHolesReviewed.Add` after the show, test before it | lead, same family |

## 5. Shared slots cleared with no owner test (13 hits)

| where | verdict |
|---|---|
| `Career.LeaveJobNow`, `AgingState` x2, `AfterschoolActivity`, `HudModel` | the docs/972 hits (`schooloppkeep` and its listed leads) |
| `Role.RemoveSimFromRole`: `mSim.AssignedRole = null` | lead: no test that the Sim's role is still this role; a second `Role` object for the same Sim would clear the newer one. No path to two roles for one Sim was found |
| `HouseParty` guest handling, `Pregnancy` (foreign visitor) | remove the guest's role by design |
| `RoleManager.DestroyAllRoleBotsBeforeSwitchingWorlds`, `RoleManagerTask` (servobot reuse) | world switch / a bot with no active role |
| `Sim` dispose, `TraitChip`, debug | whole-manager teardown |

## 6. Arrival as the only trigger (10 hits)

The 3 `CarNpcManager` hits are docs/962's (carpool fixed there, `DriveToLotInServiceCar` generic, bar-brawl police
car lead). The 5 `RouteToLot` hits (`PrivateEyeInteractions`, `OccultFrankenstein`, `UFOInvasionSituation`,
`Photography`, `MedicalJob` / `Stylist` job travel) are the Sim's own interaction failing its own walk: the
interaction ends and the Sim is free. No new sibling. ProSports game-day, prom and field-trip buses stay docs/966 L11
(they need docs/962's fallback, which is not on main yet).

## 7. Exit reason added to an owner Sim (25 hits)

`Medical` / `LawEnforcement.EndOfBeeperEventHandler`: built (docs/978). `Skill` (max level), `IdleManager`,
`SimRoutingComponent`, the posture classes and the object classes (`Grillable`, `AlarmClock`, `MechanicalBull`, ...)
act on the Sim that is using them. `Babysitter` / `BabysitterSituationBase.AttendToNeedsOfSim` interrupt the sitter
to chat with a lonely child (by design). `BurglarSituation`, `PoliceSituation`, `MaidSituation`: service workers the
situation drives. `Violin` (store): ends the watchers when the player stops; watchers are in the watch interaction.

## 8. L5 careers read in this pass

| career | read | result |
|---|---|---|
| Medical | beeper chain, emergency listener and alarm, journal, leave | docs/978, docs/979; `mNewLotListener` lead (section 3) |
| LawEnforcement | beeper chain, reports alarm, partner | docs/978; reports alarm removed in `LeaveJobNow` and `Cleanup` |
| ProSports | six game-day alarms | all removed in `LeaveJobNow` and `Cleanup`; buses are docs/966 L11 |
| Political | embezzle event, campaign funds, fundraiser | `InviteCriminalCareer` alarm (after being caught) offers the Criminal job through the normal accept dialog: by design. `CityHall.Celebrate` lead (section 4) |
| Journalism, Education | daily metric alarms | removed in `LeaveJobNow` and `Cleanup` |
| Music, Film, Science, Criminal, Astronomer | tones, metrics, start / finish | no alarm or listener beyond section 3; `Film` outfit loop `while (GetOutfitCount(Career) == 0)` is the known docs/574 shape |
| Stadium, Theatre, MovieSet, CityHall, PoliceStation, Hospital | venue alarms | object-owned and removed in the object's own handlers; `Hospital.CreateBabyWith.AfterExitingRabbitHole` loops on `SimDescription.Find(...).CreatedSim.SimInRabbitHolePosture` and so dereferences a Sim that can be gone (lead, same family as `Celebrate`) |
