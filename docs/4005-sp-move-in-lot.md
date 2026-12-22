# 4005. Story move-ins: which lot (spmoveinlot, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `spmoveinlot` (tuning `kSpMoveInLot`), default ON (logic fix).
Source `mods/ts3fixes/src/SpMoveInLot.cs`, check `Fixes.SpMoveInLotCheck run|result` (`SpMoveInLotChecks.cs`).

## The problem

- [verified, decompiled `MoveInHousehold` ctor, `LotManager.SelectRandomLotForNPCMoveIn`, `Lot.CanSupportPopulation`]
  A homeless NPC household gets a home through "Move In Household": EA collects every free residential lot (not a world
  lot, not reserved, not an apartment or dorm, no household, not a community lot) that passes
  `CanSupportPopulation(members)` (a fridge and enough bed spots, a bot bed first when the household has a servo), and
  takes one at random, all equally likely.
- Neither the household's money nor the home's size counts: a broke single moves into the town's dearest 8-bed mansion
  as easily as into a starter home. EA's own real-estate code prices a lot with `Lot.Cost` against `FamilyFunds`
  (`RealEstateManager.ChooseLot` with `doFundsCheck`, `TravelUtil`); story progression leaves both values unused. A
  uniform pick where EA already has the values reads as a shortcut.

## Fix

A swap of `MoveInHousehold+Factory.CreateAction`. After EA's factory has built the action and picked its lot, the pick
is redone among the same candidates, collected with EA's own picker and EA's `LotHelper` rule (bot-bed fallback
included):

1. lots whose `Lot.Cost` is within the household's `FamilyFunds` (all candidates when none is);
2. among those, the lots with the fewest bed spots (the closest fit, since every candidate already holds everyone);
3. one of them at random. EA's lot is kept when it is already in that set.

No new numbers and no EA tuning value changes. Nothing is charged: story move-ins stay free, as in EA. Only the "pick"
key is affected ("Move In Household (new)" is built elsewhere with its own lot). Cost: one pass of EA's picker (all
lots, cached lot metrics) per built action.

Third-party: simler90's core mod replaces `MoveInHousehold`'s ctor with its own lot picker. When its assembly is the
loaded one, nothing is swapped: the fix applies to EA's code path and has no effect where that mod replaces it.

## Counters

| Slot | Meaning |
|------|---------|
| 37650 | would: a lot the fix would change, runtime switch off (EA's kept) |
| 37651 | lots changed |
| 37652 | errors (EA's lot kept) |

## Proof status

Forced repro `spmoveinlot-force`, queue `tools/harness/queues/force-spmoveinlot-1222.json`. The agent step
`spmoveinlot_force` picks an NPC household and one of EA's own candidate lots for it that the fix does not prefer,
builds a `MoveInHousehold` with EA's factory (the "(new)" key, whose ctor makes no pick of its own), sets household and
lot by reflection as the pick ctor would, and runs `Fixes.MiAdjust` (what the factory hook runs on every new action).
`Execute` never runs: nobody moves. Off must keep the lot and raise `would` 37650, on change it and raise 37651, errors
37652 at 0. Built from code, not yet run in game.
