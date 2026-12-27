# 2075: owprobespawn: NPC spawn-spot probes hidden from Overwatch's stuck check

Status: built 2026-12-12 from decompiled code and a player log, default off, NOT RUN in game. Sub-switch of
`owprobeplans` (`OverwatchProbe.cs`, docs/163 §9); it hides nothing unless `owprobeplans` is on too.

**Why.** `Sim.IsPointInLotSafelyRoutable(lot, pos)` plans a route from `pos` to the lot's 4 corners and 4 edge midpoints
with the Sim it is called on as the route's follower [verified, decompiled]. When EA places an NPC it calls that method
on `PlumbBob.SelectedActor` as a stand-in (`Service.CreateSim`, `SimDescription.Instantiate(Lot, ResourceKey)`,
`Role.StartRole`; docs/783 §1). Each failed spawn spot is then a failed plan whose follower is the selected Sim. NRaas
Overwatch's Stuck Check V2 (`StuckCheck.OnPostPlan` on `Route.PostPlanCallback`) counts failed plans per follower while
that Sim has not moved, and resets the Sim once the count passes its limit. In a player log (2026-12-12), 13
`routefail probe` lines for spawn spots (`FailedBecauseDestinationPortalLocked`, from `Service.CreateSim` under
`Service.FindAssignmentOnLot`) were counted against the selected Sim while it slept. Overwatch then reset it, and its
own ScriptError lists `OnPostPlan / FailedBecauseDestinationPortalLocked / 13` with that stack.

**Fix** (`FewerPlans.cs` `RoutableCacheHook.RoutableHook`, `OverwatchProbe.cs` `OwSpawnEnter`, rule
`OverwatchProbeCore.SpawnVerdict`; switch `owprobespawn`, tuning `kOverwatchIgnoreSpawnProbes`, default off).
- **Where.** `RoutableHook` is the body swap of `Sim.IsPointInLotSafelyRoutable`. It is installed at startup
  unconditionally (`ApplyFewerPlans`), so every caller goes through it: EA's spawn paths, `FindRoutablePointInsideNearFrontDoor`,
  `AttemptToFindSafeLocation`, mods, and our own checks.
- **Which calls.** A check whose spot is more than 1.5 m from the Sim it runs on (the limit `routefailprobe` uses,
  `RhEntry627.cs`) is a probe for someone else. It is marked like an EA stuck-check probe: (Sim, current task) in
  `sOwProbe` for the length of the check, in try/finally. Overwatch's `OnPostPlan` patch then returns at once for the
  plan of that Sim in that task. A check of the Sim's own spot (`IsInSafeLocation`, `AttemptToFindSafeLocation`'s first
  try) stays counted, as before.
- **What else stays the same.** The mark is per task, so the selected Sim's own routes on its own task still count
  while a spawn check sleeps on an async plan (`routableasync`). Other `PostPlanCallback` subscribers, the check's
  result and the spawn itself are unchanged. Logging (`routefailprobe`) is unchanged.
- **Off.** Nothing is marked; a spawn probe is counted (9811).
- With Overwatch absent, or its `OnPostPlan` not patched, the hook does nothing.

**Counters** 9810 spawn-spot probes marked (hidden from Overwatch; the hidden plans themselves add to [293]
`owprobeplans_hidden`), 9811 spawn-spot probes left counted (`owprobespawn` or `owprobeplans` off). Reservation
`fixes-9810` (9812 spare). 24640 errors (block `fixes-24640`). Counter dump: `owprobespawn_would` (9811),
`owprobespawn_fixed` (9810), `owprobespawn_errors` (24640). `OwProbeSpawnCheck("result")` writes one line to ts3native.log.

**Proof.** Self-test `tools/selftest/owprobe` (+11 checks: the 1.5 m limit both sides, switch table, the per-task mark
nested in a stuck-check mark). Forced repro `owprobespawn-force`, queue `tools/harness/queues/force-pr1156-1221.json`.
The agent step `owprobespawn_force` makes EA's spawn check on the selected Sim for a spot on another lot. Off: 9811
goes up and no plan is hidden. On: 9810 and 293 go up. It needs NRaas Overwatch loaded; without it the setup fails the
job. Built from code, not yet run in game.
