# 783: NPC spawn probes and seen go-home fades (user log 12-09)

2026-12-09, decompiled + one player log (79-min session, Icolopolis, build 0.36.308-m1201, experimental switch set).
Built, default off where it changes play, NOT RUN in game. Branch `post/npcspawnprobe-1209`. Counters 8500-8509, 8710-8719 (§3).

## §1 Spot probes run on the selected Sim (lead 2)

**Log.** 28 `routefail: <household Sim> ..., spot probe at ... (stand-in for a placed NPC, not this Sim's route), PlanFromPoint
sync FailedBecauseDestinationPortalLocked` lines, all at upper-floor heights (y 24.6 to 49.6). Callers (from the lines' own
frames): `Service.CreateSim < Service.FindAssignmentOnLot < FakeMetaAutonomy.FindAssignment` 10,
`SimDescription.Instantiate < ActiveFireFighter.RegularWorkDayGoToWorkHandle` 6, `< Role.StartRole` (Bartender 6,
Paparazzi 3), `< LunarCycleManager.PossiblySpawnZombie` 3. Every Instantiate line shows `SimDescription.InstOrig`, so
`residentspawnslot` (docs/582 B5 §8) was installed and on; `residentspawnwalk` (B8 §8) was not in the player's set.

**Root [verified, decompiled].** `SimDescription.Instantiate(Lot, ResourceKey)` tests each lane slot of the resident's
`GetAssociatedNPCDoor`, then the routing spot of each elevator on another level, with
`PlumbBob.SelectedActor.IsPointInLotSafelyRoutable`, then falls back to `Service.GetPositionNearLotCorners`
(`Sim.ActiveActor`). `Service.CreateSim` tests the door slots the same way, then a free level-0 elevator. The plan from an
upper floor to the lot edge rides the elevators; `ElevatorDoors.IsAllowedThrough` refuses them to a selected Sim that is not
on its home lot (`DoorRestriction`, reported as `FailedBecauseDestinationPortalLocked`). That refusal does not fill
`SimRoutingComponent.LockedDoorsDuringPlan` (only `Door` portals do, `Sim.OnPortalPathPlan`), so `residentspawnslot` sees no
locked door and keeps the failure; the Bartender run shows two passes over the same three spots (no slot accepted). The fix
for this case exists: `residentspawnwalk` judges the spot with the resident's own rules (elevator open to an NPC of that lot,
door locks by `CommonDoor` rules). It is default off and not yet proven; this log is field evidence for it.

**Built here (logging only, under `routefailprobe` + `routefaillog`):**
- The probe line is now `routefail probe: for <placed NPC> 0x<id> (router <selected Sim>, its door rights), spot ...,
  from <EA frames>, goal ..., N ms, route ...`: it names the NPC being placed (residentspawnslot's per-task context) and no
  longer carries the selected Sim's name and interaction in the `routefail:` form, so log tools stop counting it as that
  Sim's route failure. `an NPC` when no resident context is set (rabbit-hole and corner probes). Counter 8507.
- New `residentspawn: <NPC> 0x<id>, spot ... level L: selected Sim's plan failed, locked doors N (<first door kept>) ->
  <outcome>` after each re-judged spot: accepted / would accept by residentspawnslot or residentspawnwalk, or kept with the
  reason. 10 lines a minute. Counter 8508.

**Repro** `npcspawn-resident-upper` (Baseline-BP): helper `Fixes.NpcSpawnProbeForce pick|spawn|service|remove` picks an
upper-level resident outside the world, spawns it by EA's `Instantiate(Lot)` and by `Service.CreateSim`, and reports where EA
put it (door / elevator / other) with the counter deltas. Arms: residentspawnwalk off, on.

**Not changed (siblings).** `Service.GetPositionNearLotCorners` (Service.cs:1111-1132) uses `Sim.ActiveActor` both to find and
to check the spot; its callers (RoleManagerTask, Burglar, Firefighter, TimeTraveler, Instantiate's last fallback) inherit it.
Inside Instantiate / CreateSim the active Sim's verdict already goes through the resident re-judge (the active Sim is the
selected one). Outside that context the spots are ground-level lot corners, where the active Sim's and the NPC's answers agree
in practice, and the log has no failed corner probe (0 of 28): left as a lead. `Windows.TestCanBeSetOnFire`
(Windows.cs:1121) plans with `Sim.ActiveActor` without a null check: lead (null guard only).

## §2 Seen townies fade out on the way home (lead 7)

**Log.** 14 `routefail job: ..., GoToVirtualHomeInternal target Lot, ... result 10` (FailedBecauseNoDestinationSpecified,
0 ms, `nodes 0 in 0 plans`), 11 of them `seen npc`; 17 `VisitLot target Lot ... result 10`. The job lines carry no lot.

**Root, VisitLot [verified, decompiled].** `VisitLot.Run` calls `Lot.RouteToMailbox(..., doRoute: false)`, which creates the
route before it asks `PlanToMailbox`; on a lot with a callbox and no mailbox (apartments) it returns false with an unplanned
route, and VisitLot still runs `DoRouteWithFollowers` on it: one empty plan (NoDestinationSpecified, 0 ms, `DoRouteFail`
false), then its own `PlanToLotEx` fallback. Harmless and no fade: not fixed.

**Root, GoToVirtualHomeInternal [partly verified].** `Run` routes with `BuildableShells[0].RouteInsideShell` or
`RouteToLot(VirtualLotHome)` (`Lot.PlanToLot` -> `Route.PlanToLotCore`: one `LotDestination`); on failure the next line is
`FadeOut(yield, destroyObject)` + `Sleep`: a seen Sim vanishes where it stands. Why the planner had no destination for those
lots is not in the log (lot id, shells, entry points are not printed). The follower ids are all recent objects (spawned role /
service Sims); no boat matched. **Diagnostic built:** `vhomenodest:` line (logging only, routefaillog) for every
NoDestinationSpecified plan of a Sim (or the boat it drives) in GoToVirtualHomeInternal or VisitLot: target lot (residential
or community, shells and main door, entry points, mailbox, callbox, virtual slots), its virtual home, where it stands, seen.
Counters 8505 / 8506.

**Fix built: `vhomefadewalk`** (default off, NPCs only; hooks installed only when on at load). When EA's route of a
GoToVirtualHomeInternal run fails for a Sim someone may see (UfWhy), the Sim first walks (ordinary route, `DoRouteFail`
off, no teleport) to the road spot EA's own off-screen search gives (`World.FindPlaceOnRoadOffScreen`, footpath, 30 m then
200 m, as `Service` does), then EA's fade runs as before. Unseen Sims, household / selectable Sims and runs where the Sim already stands
on the lot are EA's. Nothing else in `Run` changes. Hooks: `RoutingComponent.RouteToLot(ulong)`,
`ShellWithDoor.RouteInsideShell(Sim)` (answers unchanged; the step runs only in the same task and for the same Sim as a
GoToVirtualHomeInternal run, context from `RouteFixes.cs` VirtualHomeHook). Counters: 8500 walked, 8501 would (off), 8502
unseen, 8503 no road spot / walk failed, 8504 errors. Rule self-check `tools/selftest/vhomefadewalk` (32 inputs + 11 cases).

**Repro** `vhomefadewalk-force` (package built `--on vhomefadewalk`): helper `Fixes.VhomeFadeWalkForce` puts a townie next to
the selected Sim with the nearest shell-less lot as virtual home and, test only, makes EA's RouteToLot of that Sim's run fail
unplanned (the field failure). Off: gone where it stood; on: walks off, then fades.

**Not changed (siblings).** Moved to §3 (built). `CityHall` ceremony (CityHall.cs:697-698): low, lead.

**Road spot fix (2026-12-10, after s2798 / s2804).** s2804's off arm reported EA's off-screen road spot "yes 200 m"; the on
arm, with the test Sim 4 m further on, had none, so the walk never started (8503 +1, gone=True, no move). The engine answers
points about the asked distance away, not inside it, and the old `GoalOk` refused anything past exactly 200 m. Now the search
follows `Service.GetPositionNearLotCorners`: ask 30 m, then 200 m, take the first answer within 1.25x of the ask (and at least
4 m away); the "no off-screen road spot" and setup lines say why none was taken (per ask: none, or refused with the first
distance). Shared by vhomefadewalk, servicefadewalk and the repro setup. Self-check cases added. Built from code, not yet run
in game; rerun `vhomefadewalk-force`.

## §3 Sibling fades (built 2026-12-09, NOT RUN)

- `GoToVirtualHome.Run` (the outer interaction; Sim.cs:4613) fades in place (`FadeOut(yield, destroyObject)`, on the Sim's own
  task) when it found no lot or could not push GoToVirtualHomeInternal. Same rule and switch (`vhomefadewalk`): hook on
  `GameObject.FadeOut(bool, bool)` (installed only when on at load), acting only when the Sim's current interaction is exactly
  `Sim.GoToVirtualHome` and the call runs on the Sim's own task; the walk of §2 runs (shared helper), then EA's fade.
  Counters 8710 walked, 8711 would, 8712 unseen, 8713 no spot / walk failed. The seen test of both sites now also needs live
  mode (UfWhy calls every Sim seen in travel, shutdown and build mode).
- `ServiceSituation.CleanUp` (ServiceSituation.cs:762-768) fades a service worker with no virtual home in place:
  `LeaveLot.OnEnterFailed` pushes `DriveAwayInServiceCar` with `OnRouteFailed` = `Exit()`, so a failed drive-away makes the
  maid / repairman / other worker vanish on the player's lot in view. [verified, decompiled] The failure callback comes from
  the interaction queue (end of the interaction, or `AddNext` when its Test fails) and a cancel can come from another task:
  CleanUp is not on the worker's own task, so no route can run inside it. **`servicefadewalk`** (default off, hook on
  `ServiceSituation.CleanUp`, stacked over serviceshowalarm's, installed only when on at load): when EA would fade a shown,
  standing (not in a car) worker on a real lot that someone sees, in live mode with no game-state cleanup pending, EA's
  CleanUp runs with `mDestroyWorkerOnExit` lowered for that one call (everything else as EA: role, service, alarm, car), then
  the worker gets EA's own `Terrain.GoHere` (High priority, an ordinary walk) to the off-screen road spot EA's search gives,
  and a 1-minute alarm (no owner, so a reset of the worker cannot drop it; not persisted) runs EA's two fade calls
  (`ResetParentingHierarchy`, `FadeOut(false, true)`) once the walk is over, nobody sees the worker, or after 30 sim-minutes.
  No spot or Go Here not queued: EA's fade at once. Counters 8714 walked, 8715 would, 8716 unseen, 8717 no spot / not
  queued, 8718 deferred fades, 8719 errors (both sites). Not covered: a save made mid-walk loads a role-less worker (the alarm
  is not saved).
- Review fixes on top (code only, not run in game): the walk before EA's fade is for a Sim that stands in the world and has no
  parent, at all three sites (a boat's driver or a carried Sim keeps EA's fade); when EA's CleanUp throws, EA's fade runs at
  once and the exception goes on; when CleanUp put the worker in a car or out of the world, EA's fade at once (8717); the
  alarm asks again before every fade whether the worker is still a service household Sim with no home and in no other
  service, else the fade is dropped and he stays.
- Self-check `tools/selftest/vhomefadewalk` (64 inputs + 30 cases).
- 2026-12-11 correction [verified, decompiled `DriveAwayInServiceCar.Run`]: when the drive-away itself fails (car and
  `WalkOffLot` both), its `finally` already fades the worker (`FadeOut(false, false)`) and `RemoveFromWorld`s him before
  `OnRouteFailed` -> `Exit()` reaches CleanUp, so the seen fade of that path is EA's `finally`, not CleanUp, and is not covered.
  CleanUp's seen fade remains for every other `Exit()` while the worker stands on the lot (`RouteToLot.OnRouteFailed` after
  its 3 tries, `OnParticipantDeleted`). `SfwDecide` now also
  needs the worker `InWorld` (standing), so an already-removed worker keeps EA's CleanUp as is.
- Forced repro `servicefadewalk-force` (2026-12-11; `ServiceFadeWalkForce.cs`, test only): EA's repairman is called
  to the active home lot (`Repairman.MakeServiceRequest`); the helper calls the situation's `Exit()` (what the failure callbacks
  call) the first sim-minute he stands on the lot in `Fixing` / `HangAroundBeforeLeaving`. Off: BROKEN (gone, would +1); on:
  FIXED (walking, moved >= 3 m, walked +1), then EA's deferred fade (8718 +1).
- 2026-12-11 run sfwforce1211b (VOID): the repairman wait was checked at once (the step's `mustMatch` was checked before
  its `until`), and vhomefadewalk's on arm really walked (32 m, 8500=1) but was gone at the state read 10 s
  later. Both helpers now return a `poll` dictionary for the waits and keep the farthest distance moved (sampled every 0.25
  sim-minute) for the verdicts.
- 2026-12-11 run sfwforce1211c: EA's removal moved the faded Sim far away, read as 1702.6 m moved; both samplers now stop
  at a jump of over 100 m in one sample.
- 2026-12-11 run sfwforce1211d [measured, both repros PASS]: `servicefadewalk-force` off `max moved 0.0 m; walked +0,
  would +1, errors +0; controls ok=True; verdict: BROKEN`, on `max moved 26.6 m; walked +1, would +0, errors +0;
  controls ok=True; verdict: FIXED`, then gone with deferred fades 8718=1, errors 8719=0. `vhomefadewalk-force` off
  `max moved 0.6 m` with would 8501=1; on `max moved 32.2 m` with walked 8500=1, errors 8504=0. The `InWorld` guard
  above is not reached by either repro (the helper calls `Exit()` while the worker stands on the lot): it is from the
  code reading only.

### §3.1 `servicefadewalk` InWorld guard (2026-12-11, post/sfwguard-1211): pre-mortem and static review

- What it changes: `SfwDecide` passes `standing = Parent == null && InWorld` where v0.3.4 passed `Parent == null`. A worker
  that is no longer in the world gets EA's CleanUp unchanged (no Go Here, no deferred-fade alarm, destroy flag left as EA set it).
- Static review [verified, decompiled `DriveAwayInServiceCar.Run`]: its `finally` fades the worker without destroying him and
  calls `RemoveFromWorld` when he has no virtual lot home (every EA service worker); a failed drive and walk-off then
  returns false, and the situation's route-failed callback calls `Exit()` -> CleanUp with that worker out of the world. In
  v0.3.4 `SfwDecide` saw him as standing (no parent), so with the lot test passing it could clear the destroy flag
  and queue a Go Here for a Sim that is not in the world. With the guard that case returns EA's path.
- Pre-mortem: (1) a worker briefly out of the world for another reason at CleanUp (e.g. mid-reset) now gets EA's fade, which
  is what EA does anyway, so the guard can only give EA's behaviour back, never a new one; (2) the case it guards was not
  reached in game: neither forced repro fails the drive-away, so the guard is from the code reading only; (3) no effect on the
  seen-worker walk proven by `servicefadewalk-force` (the worker is in the world there, `InWorld` true).
