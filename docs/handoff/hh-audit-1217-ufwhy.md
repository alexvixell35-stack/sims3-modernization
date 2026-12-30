# Handoff: hh-audit-1217-ufwhy (bugfix/hh-audit-1217-ufwhy)

WIP commit: UfWhyCut core split done, builds, unseenfb selftest passes. Context cap reached.

## Done
- `UfWhyCut` (UnseenFallback.cs) + `SafeUfWhyCut` (AutLive.cs) + pure `UnseenFallbackCore.HouseholdLine(cut, player)` used by UfWhyBody.
- AutLive: why0, whyR (rows :472/:535), snap checks :542 :554 :1326 :1394, flip :1535 -> SafeUfWhyCut. hhLift now always false (dead, left).
- UnseenFallback: UfStuckDefer (:1087) UfWhyCut; plan (:1206) split `why` (teleports: pre, leave, UrRepair, UfCutRecover) / `cutWhy` (kdWhy, GvaSend, no-retry, plan cut); driverless cutWhy = 0 (row :109); UfVehicleNpcOnly household-occupant loop dropped (row :519; FailReplanBoat.cs:58 also calls it).
- UnseenFallbackSites: UfSiteWhy UfWhyCut; FinishWalk flag gated `!IsPlayerSim`.
- UnseenThrottle: SimUnseenBody IsPlayerSim line dropped (:75); park why SafeUfWhyCut (:192); HouseholdLeak + [1049] calls deleted (:217).
- BirthRoute.cs:349 own `IsPlayerSim(mom)` bail (placement teleport).
- WakePark :114/:117 UfWhyCut.

## Not done (rows untouched)
- BirthRoute.cs:221 + BirthRouteChecks.cs:43
- StuckJobs83.cs:69/:97/:189/:210
- UnseenFallbackCore.cs:96 IaFailMemo.Eligible + UnseenFbTest.cs:402
- UnseenSkip.cs:134/:168/:208/:297 + tools/selftest/unseenskip/UnseenSkipTest.cs:23,26,43,45,46
- Mutants on HouseholdLine not run; selftests of autlive, householdtoo, wakepark, unseenthrottle not run.
- Open: goalhhexempt UfGoalWhy still applied to cutWhy (household route home -> kGoalHousehold keeps cuts off); integrator decides.
- [1049] unseenpark_household_held: registry/builds.json/ts3agent PatchHandlers.cs/mono-park-* queues still name it (integrator).
