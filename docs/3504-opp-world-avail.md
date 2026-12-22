# 3504. Opportunities the world rule refuses are still offered (oppworldavail, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `oppworldavail` (tuning `kOppWorldAvail`), default ON: a logic fix
with EA's own outcome, decided earlier. Source `mods/ts3fixes/src/OppWorldAvail.cs`, check
`Fixes.OppWorldAvailCheck run|result`. Counters 34632-34634 (34635-34639 spare).

## What EA's code does

- [verified, decompiled `OpportunityManager.AddOpportunityNow` (6 args)] refuses an opportunity whose
  `TargetWorldRequired` is `SunsetValley` (meaning the Sim's home world) when the current world is not the Sim's home,
  or names another world that is not current.
- [verified, decompiled `Opportunity.IsAvailable`] checks pets, repeat, chain, requirements and the delegate, not the
  world. Every candidate path trusts it: `EventOpportunity.IsEligible` (via `IsOpportunityAvailable`), the phone pick
  `GetRandomOpportunityForSim` (household calls, PrivateEye cases, celebrity calls, job board), rabbit-hole and skill
  hand-outs.
- Shipped data (lead scan of the Opportunities tables): 66 Skill phone opportunities for the home world, 2 for
  FutureWorld; 80 career event opportunities for the home world, 11 for FutureWorld.
- Effect away from home (Oasis Landing, a vacation world): a call is placed, answered and charged to the daily counter,
  then refused (`OpportunityCall.GetQueryResponse`); a career day's event is used up with nothing shown; a job board
  pick is wasted.

## Fix

A swap of `Opportunity.IsAvailable` (only when on at load) that applies AddOpportunityNow's world rule first, then runs
EA's body. Overrides that call `base.IsAvailable` (LocationBasedPetOpportunity, StayLateOpportunity) get it too. Same
answer AddOpportunityNow gives, given before a call, a roll or a pick is spent on it; the rule is also the cheapest test,
so world-refused entries skip the requirement scans. No tuning changes.

## Counters

| slot | meaning |
|---|---|
| 34632 | would: a world-refused opportunity reported available (runtime switch off) |
| 34633 | refused early |
| 34634 | errors |

## Forced repro

`oppworldavail-force`, queue `tools/harness/queues/force-oppworldavail-1222.json`, agent step `oppworldavail_force`. The
step finds an opportunity with no world rule that is available to the active Sim, sets its shared
`TargetWorldRequired` to a world other than the current one, asks `IsAvailable` and runs EA's `AddOpportunityNow`
(allowReject false); undo restores the field.

- off arm: `verdict: BROKEN` (available, then refused, would 34632 up).
- on arm: `verdict: FIXED` (not available, refused 34633 up). errors 34634 stay 0.

## Overlap

opppickorder (docs/3507) reorders the filters in `GetRandomOpportunityForSim` and calls `IsAvailable`; the two compose.
oppsuppresscards (docs/3503) is a different method. No simler90 or NRaas patch on `IsAvailable`.
