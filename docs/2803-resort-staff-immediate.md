# 2803. Resort staff asked for "immediately" still wait 10 sim-minutes in the tower (resortstaffimmediate, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `resortstaffimmediate` (tuning `kResortStaffImmediate`), default ON
because it restores EA's intended behavior. Source `mods/ts3fixes/src/ResortStaffImmediate.cs`, check
`Fixes.ResortStaffImmediateCheck run|result` (`ResortStaffImmediateChecks.cs`), forced repro `resortstaffimmediate-force`
(queue `tools/harness/queues/force-resortstaffimmediate-1222.json`).

**Gameplay change, stated plainly:** with the switch on, a resort clerk, bartender, food-stand worker or maintenance
worker that EA hires "immediately" comes out of the resort tower right away (EA's own no-wait tower exit) instead of
idling 10 sim-minutes inside it plus the tower's exit stagger. The Sim still plays the exit animation at the tower door
and walks: no pop-in, no teleport.

## What EA's code does

- [verified, decompiled `ResortWorker.FindAssignmentForObject`] every resort staff hire runs
  `situation = CreateSituation(...)` and then `situation.Immediate = true`.
- [verified, decompiled `Service.FindAssignmentOnLot`] other services (resort maintenance included) run
  `CreateSituation(...)` and then `situation.Immediate = immediate`, the request's bImmediate.
  `ResortManager.HourlyCheck` requests maintenance with `bImmediate: true`.
- [verified, decompiled `ResortWorkerSituation` / `ResortMaintenanceSituation` constructors, `Situation.SetState`] the
  constructor already sets the first state: `SetState(new RouteToLot<..>(this))` (maintenance through `GoofTest`), and
  `SetState` calls `Initialize` at once, so `RouteToLot.Init` -> `ServiceSituation.DoRouteToLot` runs inside the
  constructor, while `Immediate` is still false.
- [verified, `DoRouteToLot`] with `Immediate` false and a resort worker on a lot with a resort tower, it queues
  `IResortTower.GetExitTowerDefinition()` (the waiting `ExitTower` definition) on the worker.
- [verified, `ResortTower.ExitTower.Run`] the waiting definition runs `DoTimedLoop(10f)` and then
  `ExitRabbitHoleAndRouteAway`, whose `AnimateExitRabbitHole` also waits until `kNpcExitFreq` sim-minutes passed since the
  last Sim left that tower. The `SkipWaitSingleton` definition runs `ExitRabbitHoleAndRouteAwaySkipWait` (the same exit
  animation and `RouteOutside`, no waits). EA uses it only for the NPC resort wedding (`ResortManager`).
- [verified] so the flag is dead on the first route: it is read only on a retry after a failed route (where EA's branch
  places the Sim on the lot).

In play: every resort staff hire idles 10 sim-minutes plus the stagger in the tower before walking to its post; desks
and bars stay unmanned that long after each shift change or arrival.

## Fix

A swap of `ResortTower.ExitTower.Run` (private nested interaction, found by reflection; the hook goes in only when the
switch is on at load). When the queued definition is the waiting one and the actor is the worker of a `ServiceSituation`
on the tower's lot whose `Immediate` is set, the hook runs EA's SkipWait body (`AddToUseList`,
`ExitRabbitHoleAndRouteAwaySkipWait`). Every other ExitTower (visitors from `VisitCommunityLot`, staff without the flag)
runs EA's body unchanged. EA's literal Immediate branch (place the Sim at a good location on the lot) is not used: it
would be a pop-in on a lot the player may be watching. Flipped off at run time the hook keeps EA's body and counts the
case as "would". All Sims (an EA-intent fix; `ExitTower`'s own test admits NPCs only).

## Counters

| slot | meaning |
|---|---|
| 30130 | would: an Immediate worker's waiting tower exit, runtime switch off, EA's wait kept |
| 30131 | fixed: the exit run without the wait |
| 30132 | errors |
| 30133-30139 | spare |

## Forced repro

`resortstaffimmediate-force` (agent step `resortstaffimmediate_force`, `ForceResortStaffImmediateHandlers.cs`), save
Baseline-IP-Spring: setup picks a lot with a resort tower (the active household's resort first) and EA's
`ResortMaintenanceHigh` service; trigger makes EA's own `MakeServiceRequest(lot, active, invalid, bImmediate: true, 1)`
(as `HourlyCheck`) and runs EA's protected `Service.CheckForAssignment` at once, so a maintenance worker is made, its
situation queues the waiting exit and then gets `Immediate`. The step waits 20 s for the exit to start. Off arm: would
30130 up, verdict BROKEN. On arm: fixed 30131 up, verdict FIXED. Errors 0. Undo ends the situation (EA's `Exit`).
Not run yet.

## Siblings

- Same shape (flag set after the constructor's first route), other services: every `Service.FindAssignmentOnLot`
  caller with a `bImmediate: true` request whose situation starts `RouteToLot<,>` in its constructor:
  candidates from a grep of `bImmediate: true` are `UniversityMascot` (welcome kit), `SocialWorkerChildAbuse`
  (ScientificSample), the `Lot.cs` and `CaregiverRoutingMonitor` caregiver requests [inferred: the shared
  `FindAssignmentOnLot` order; each situation's constructor not read one by one]. There EA's Immediate branch would place the Sim on the lot (a pop-in), so restoring it is a
  movement change, not an exact fix: **lead only, not fixed** (would need its own default-off switch and a camera-safe
  test). Police and Babysitter route themselves and do not read the flag.
- No efficiency change: the code touched (`ExitTower.Run`, `DoRouteToLot`) has no repeated work worth a switch.

## Overlap

None with #1150 (check-in warnings), #1334 (resort worker motives) or the 12-22 resort staffing pass leads (B1/P1 touch
`FindAssignment`, not the tower exit). On a 4x or streamed world nothing changes: the test is per interaction.
