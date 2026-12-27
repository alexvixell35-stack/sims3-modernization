# 2367: fire reaction, rescheduled repoman and stray pet pool rescue (`firesvcnull`, `reporeschedfire`, `poolstraypet`)

2026-12-21. Decompiled code (ilspycmd), built from code. `firesvcnull` and `reporeschedfire` passed
their forced tests in game on 2026-12-27 (off BROKEN, on FIXED); `poolstraypet` was not run in game. Three switches, all default ON since 2026-12-21, each
swapped only when True at load (`ApplyTuned`). Source `mods/ts3fixes/src/FirePool.cs`, rules in `FirePoolCore.cs`,
check `tools/selftest/firepool` (15 checks, 9/9 mutants).

## firesvcnull

`FireSource+ReactToFire.DoHumanReactions` sets its "repoman" and "burglar" flags from `Actor.Service` at the start. After
the whole reaction (route, panic, extinguish) it calls `ServiceSituation.FindServiceSituationInvolving(Actor) as
RepomanSituation` (or `BurglarSituation`) and calls `RescheduleRepossessionThenLeave` / `SetToLeave` on the result with
no null test. A situation that ends during the reaction (its `CleanUp` clears `Service`) gives a
`NullReferenceException`; `RunInteraction` rethrows it and the Sim is reset.

Fix: a `NullReferenceException` out of `DoHumanReactions`, for an actor that had a repoman or burglar service at the start
and has no service situation now, ends the reaction with false. Every other throw is rethrown, and every run that
returns is EA's. Counter [12790]. An IL patch at the two call sites would be narrower; the wrapper keeps the change in
managed code with the same outcome.

## reporeschedfire

`RepomanSituation+RepoWithRegularRouting.Init` repossesses when the lot has no fire. With a fire it pushes the fire
reaction only when the visit was not rescheduled (`mbRescheduledVisit`); a rescheduled visit gets nothing pushed and no
state change, so the repoman stands with no way out. The flag is set by `RescheduleRepossession.Init`, which then sets
the situation to `Leave`; the persisted reset alarm (`mResetRepomanOnLoad` from `OnReset`) can still run
`CheckIfUberRoutingNeeded`, which leads through `RepoWhileRoutingThrough` / `RepoTeleport` back into a new
`RepoWithRegularRouting`. Fix: that case leaves through EA's own `SetStateToLeave` (so an open `repoarrivesettle` hook on
it, #1115, also runs). Counters [12791] left, [12792] would leave (off).

## poolstraypet

`GetOutOfPool.Run`: a pet in motive distress still swimming after the route to the edge gets EA's rescue (fade, standing
posture, teleport, fade in). Its spot is `FindGoodLocationNearby`, else `FindPlaceOutsideLot`, else
`World.LotGetPtInside(Actor.LotHome.LotId)`. A stray pet has no home, so the last fallback throws. Fix: that throw, when
the actor is a homeless pet, still swimming, in motive distress and on a real lot, finishes EA's rescue to
`World.LotGetPtInside` of the current lot and returns false, which is what EA's run returns after the rescue. This is
EA's own emergency teleport with a different fallback point, not a new teleport. Counter [12793]; errors [12794].

## Lead checked and not built

`RepairableComponent+ServoBotRepair.Run` ignores `DoTimedLoop`'s result, so a cancelled repair still repairs and, from a
social, queues the next broken object. The fix needs a change in the middle of `Run`, and that `Run` is already
IL-patched by simler90's core mod (`99_s13_repairablecomponent`, docs/data/ilpatch-convert.csv); NRaas Hybrid replaces
the interaction too. Left alone so our swap does not undo or fight a patch that is not ours.

**Default ON (2026-12-21).** `firesvcnull`, `reporeschedfire`, `poolstraypet` now default to ON (`kFireSvcNull`, `kRepoReschedFire`, `kPoolStrayPet` True in the tuning XML and in `Instantiator.cs`): each restores EA's own intended behaviour (EA's own release, guard or answer path), so it ships on for every Sim. Set the tuning to False to turn it off.
