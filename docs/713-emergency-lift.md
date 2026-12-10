# 713: Firefighter locked out of an apartment elevator during an emergency (`emergencylift`)

2026-12-09. Player report (Apex Radiance build, Bridgeport): "a large house fire emergency, after putting out all the
fires i cant use the lift to go to inside the apartment to rescue sims". Decompiled EA code (ilspycmd), the player's
`ts3native.log`. Built from code, offline self-check; **not yet run in game**.

## 1. What the log shows

- The firefighter (household Sim) answered the call (`RespondToEmegency`), worked the window fires (about 1,000
  `ExtinguishWindow` sync plans failing `FailedBecauseNoDestinationSpecified` for upper-floor spots), then his
  `Extinguish` orders for a fire in the lobby failed `FailedBecauseDestinationPortalLocked`.
- After the fires the player used the lobby **Callbox** ("Call Up") three times: the elevator's ride interactions were
  greyed out. Their only refusal with a tooltip is `CanTravelInElevator` false, "Reserved for residents".
- Route diagnostics list the lot's portals as `ElevatorDoors` / `ElevatorInterior` with free lanes (no portal was
  stuck, reserved or broken). No elevator, door or fire fix of ours acted (no `elevskip`, `elevparked`, `fireclip`,
  `reachassist`, `doorstop`, `slidehang` lines; `doorgen` never memoizes elevators and its door asks were 0).
  `kFireGreet` (docs/681) was off.

## 2. Cause [verified, decompiled]

`ElevatorDoors.CanTravelInElevator(Sim)` on a lot with virtual residential slots (apartment buildings) lets ride:
Sims on their home lot, greeted Sims, a ghost hunter whose job is on the lot, a private eye breaking in, NPC service
Sims; every other non-NPC Sim may only use a ground-level elevator. `ElevatorDoors.IsAllowedThrough` (the planner's
portal check) and the four ride Tests ask it. The active firefighter is not on the list: EA relies on the greeting
(`RespondToEmegency.Run`, `FireFightingJob` large-fire setup greets the selected Sim). A household's greeting on a lot
is dropped as soon as one of its Sims leaves the lot with no member inside (`Sim.InternalOnSetLotCurrent` ->
`UpdateVisibleLotsForActiveHousehold`; `GoOutside` -> `UngreetLotIfNoOneIsInside`) and nothing greets again
(docs/681). The ungreeted firefighter then also gets every private door of the lot forbidden at route setup
(`SimRoutingComponent`, the `IsGreetedOnLot` door list), which matches the locked-portal Extinguish failures.

EA's intent is clear from the same code: the ghost hunter has exactly this job-at-lot exemption, `BreakDownDoor` opens
locked doors for an active firefighter, and `CouldUseGhostRouting` refuses ghost routing at the firefighter's job lot.

Ruled out: the elevator is not burned, reset or marked on fire (no fire state on `ElevatorDoors`); `LockDoorsInRoom`
(the trapped room's doors set to Nobody, spreading through stairs and elevators, docs/863 lead 3) locks only `Door`s,
never elevators, and those doors are EA's "break the door down" task; the rescue interactions do not refuse portals.

## 3. Fix (`EmergencyLift.cs`, `EmergencyLiftCore.cs`, default off)

`CanTravelInElevator` also answers yes when the Sim's current job (`Occupation.CurrentJob`, via EA's
`Occupation.SimIsWorkingAtJobOnLot`) is on the elevator's lot: the ghost hunter rule for every active-career job
(firefighter, designer, stylist). Only EA's "no" is changed; hidden neighbour units and door locks are `CommonDoor`
checks and stay EA's; no teleport, the elevator is ridden normally.

- `emergencylift`: NPC Sims (firefighter coworkers, whom `FireFightingJob` greets but who are not service Sims).
- `emergencylifthh`: household and selected Sims (the reported case).
- Installed from `ApplyTuned` only when one switch is on at load; swaps `ElevatorDoors.CanTravelInElevator`.
- Counters [8210] NPC rides allowed, [8211] household rides allowed, [8212] would allow (switch off), [8213] errors,
  8214-8219 spare.
- Self-check: `node tools/selftest/emergencylift/run.ts`.

With `firegreet` on, the firefighter is greeted again within a sim-minute, which also reopens the elevator and the
doors; `emergencylift` answers at once at the elevator, also for coworkers and other active careers. Both together are
the full fix for the report.

## 4. Also changed: `npcstallend` leaves emergency victims alone

The log shows `npcstallend` ending the trapped victims' `FirefighterEmergencySituation+PanicInteraction` twice
(3 sim-hours each). EA re-forces the panic whenever it ends (`Panic.InteractionDone`, after `CancelAllInteractions`), so
the cancel only restarted it, and during a carry-out it could cut the victim's queue. `NpcStallEndCore.Kind` now lists
"emergency victim" (`FirefighterEmergencySituation`, `RubbleTrapped`) as an allowed long interaction.

## 5. Siblings

`tools/static/sib-emergencylift/greet-gate.astgrep.yml` lists access decisions made on `IsGreetedOnLot` (84 hits over
the decompiled code, mostly social and visit tests). Portal gates among them: `ElevatorDoors.CanTravelInElevator`
(fixed here), `SimRoutingComponent` private-door list (covered by `firegreet`), `CommonDoor.IsAllowedThrough` (strays
only), `DivingBoard` / `WaterSlide` (pool use, not job related). Police and burglar are NPC service Sims and already
ride (`IsServicePerson`).

### 5b. jobdoorgreet / jobdoorgreethh (2026-12-10, built from code, NOT RUN in game)

The private-door gate in `SimRoutingComponent.AboutToPlanRouteCallback` (every non-front door of a residential lot the Sim
does not own and is not greeted on is forbidden, unless the route sets `IgnoreGreetedStatusOnLot`) has the same gap as the
elevator: a ghost hunter, interior designer or private eye is greeted once when the job starts (`GhostHunter` job setup,
`InteriorDesigner` renovation start, `PrivateEye` break-in) and loses it when the household's last Sim steps off the lot.
`firegreet` (docs/681) re-greets the firefighter only. Fix (EmergencyLift.cs `JdgHook`, rule `EmergencyLiftCore.DecideDoor`,
selftest tools/selftest/emergencylift): when every gated lot of the plan (where the Sim stands, where it goes) is its
current job's lot, the route gets `IgnoreGreetedStatusOnLot`, as EA gives the ghost hunter's spot checks. Door locks stay.
`jobdoorgreethh` (household / selected Sims, i.e. every active-career Sim) needs `jobdoorgreet`; the hook is installed only
when `jobdoorgreet` is on at load. Counters 8214-8217. Not covered: the babysitter, butler and maid are NPC service Sims with
no `Occupation.CurrentJob` on the lot (EA only forces them through the main entrance); a household Sim has no such job, so
their greeting is a separate lead.

## 6. Leads from the same logs

- `ExtinguishWindow`: about 1,000 failing sync plans for upper-floor window spots in one emergency (EA's spot loop
  over unroutable apartment-level goals); a cost and hitch lead.
- 17 access violations inside `ApexRadiance.asi` (handled, mostly at load), one in `setupapi.dll`: Apex side.
- `npcstallend` also ends `FireSource+ReactToFire` watchers after 3 sim-hours (harmless, EA ends them with the fire).

## 7. Proof status

Built and self-checked (selftest, swap-stack-audit, fix-repro-check, proven-fixes, tuned-gate, pr-preflight). Not run
in game: no agent step gives a Sim an active-career job on a chosen apartment lot, so a forced repro cannot show the
off case. Natural test: Bridgeport firefighter, large fire in an apartment with an elevator, step off the lot once,
then ride up; with `emergencylifthh` on, counter 8211 rises and the ride is offered.
