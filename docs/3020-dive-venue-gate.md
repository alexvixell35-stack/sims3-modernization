# 3020: divevenuegate, EA's dive-lot rule for the preferred venues Initialize adds

2026-12-22. Built from the decompiled code, not yet run in game. Switch `divevenuegate` (tuning `kDiveVenueGate`), **default ON** (restores EA's intent). Counters 31760-31763.

## Cause

A Sim's preferred venues (`Autonomy.PreferredVenues`, read by `MetaAutonomyTuning` for the venue score bonus) come from `Sim.HasReasonToGoToVenue`. EA has two overloads:

- `HasReasonToGoToVenue(IMetaObject)` first applies the dive-lot rule: on a dive lot (`Lot.IsDivingLot`), a child or younger never has a reason, and a selectable Sim needs the lot's scuba level. Then it asks the tuning overload.
- `HasReasonToGoToVenue(MetaAutonomyTuning)` only checks traits, skills, career and holiday motives.

`MetaAutonomyManager.UpdatePreferredVenuesForSim` (trait, skill and career changes, `Sim.OnStartup`) uses the `IMetaObject` overload and adds or removes. `MetaAutonomyManager.Initialize` (`AutonomyManager.Startup` at world load, and `RabbitHole.Dispose` at any time) loops every public venue and every Sim in `LotManager.Actors` with the tuning overload and only adds. So in a world with dive lots (Isla Paradiso), children and selectable Sims without the scuba level get dive lots as preferred venues again, until their next trait or skill change.

`UpdateForMetaObject` has the same shape, but its only caller (`RabbitHole.OnStartup`) passes a rabbit hole proxy, never a `Lot`, so the dive rule cannot differ there. Not changed.

## Fix

A postfix on `MetaAutonomyManager.Initialize`: for each dive lot among the public meta objects, each Sim that holds it as a preferred venue is tested with EA's own `HasReasonToGoToVenue(IMetaObject)`; where it says no, the entry is removed (EA's `RemoveSimFromVenue`). That is the state `UpdatePreferredVenuesForSim` would leave. In a world with no dive lot the postfix is one pass over the public meta objects.

Gameplay change: children and selectable Sims without the needed scuba level no longer get the preferred-venue bonus toward dive lots after a load or a rabbit hole disposal. Nobody else changes.

## Counters and checks

- 31760 would (an entry EA's rule refuses left in place, runtime switch off), 31761 fixed (removed), 31762 errors, 31763 spare.
- `DiveVenueGateCheck run|result` (read-only).
- Forced repro `divevenuegate-force` (queue `tools/harness/queues/force-divevenuegate-1222.json`): marks one public lot a dive lot for one synchronous `Initialize` (raw subtype field, put back after), counts the Sims EA's rule refuses that hold it. Off: they keep it (would). On: removed (fixed).

## Sibling leads, not built

- Scuba level-ups do not re-run `UpdatePreferredVenuesForSim` (only a new skill does), so a selectable Sim that reaches a dive lot's level gets it only at the next trait or skill change.
- A Sim that becomes selectable or unselectable (household switch) keeps the dive-lot answer of its old state until its next change.
