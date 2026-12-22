# 4004. Story merges and the kept home (spmergelot, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `spmergelot` (tuning `kSpMergeLot`), default ON (logic fix).
Source `mods/ts3fixes/src/SpMergeLot.cs`, check `Fixes.SpMergeLotCheck run|result` (`SpMergeLotChecks.cs`).

## The problem

- [verified, decompiled `MergeHouseholds` ctor] The action picks two NPC households and keeps the home of the one with
  more bed spots (`Lot.GetLotMetrics().BedCount`); the other household moves in.
- [verified, decompiled `MergeHouseholds.IsValid`] Validity asks only `Household.CanMergeWithHousehold` (EA's household
  caps) and, for a homeless kept household, that nobody in the other one is pregnant. Nothing asks whether the kept home
  can hold everyone.
- [verified, decompiled `MoveInHousehold`, `MoveToLargerHouse`, `MoveToSmallerHouse`, `Lot.CanSupportPopulation`] Every
  other story move-in first asks EA's `Lot.CanSupportPopulation(members)`: a fridge, and a bed spot per member counted
  with `NumActorMembersCountingPregnancy`. So two unrelated families of four can be merged into a 4-spot house, and only
  a later `MoveToLargerHouse` undoes it. One check left out of one action reads as a shortcut, not a design choice.

## Fix

A swap of `MergeHouseholds.IsValid`: when EA's answer is true, the kept home (if any) must also pass EA's
`CanSupportPopulation` for the sum of both households' `NumActorMembersCountingPregnancy`. Two cases stay EA's:

- partners: a non-teen member of one household whose `Partner` is a non-teen of the other (EA's own test in
  `MergeHouseholds.Multiplier`, which favours these merges with `kScoreMultiplierForParners`). A couple should end up
  together; `MoveToLargerHouse` then finds them room as in EA;
- a homeless kept household (no lot): `MoveInHousehold` later picks a lot that fits, as in EA.

No new numbers, no EA tuning value changes, no change to the household caps. The player's household is never involved
(EA's `IsValid` already refuses active households). Cost: one pass over the two households' members per `IsValid`.

Third-party: simler90's core mod replaces `MergeHouseholds`' ctor, `IsValid` and `Execute`. When its assembly is the
loaded one, nothing is swapped: the fix applies to EA's code path and has no effect where that mod replaces it.

## Counters

| Slot | Meaning |
|------|---------|
| 37640 | would: a merge the fix refuses, runtime switch off (EA's answer kept) |
| 37641 | merges refused |
| 37642 | errors (EA's answer kept) |

## Proof status

Forced repro `spmergelot-force`, queue `tools/harness/queues/force-spmergelot-1222.json`. The agent step
`spmergelot_force` picks two NPC households EA lets merge (not partners) whose sum does not fit the kept home, builds a
`MergeHouseholds` with EA's own factory, points it at the pair by reflection and calls `IsValid` only (`Execute` never
runs; nothing in the world changes). Off must read `IsValid = True` and `would` 37640 up, on `IsValid = False` and
37641 up, errors 37642 at 0. Built from code, not yet run in game.
