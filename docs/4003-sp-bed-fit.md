# 4003. Story moves and bed counting (spbedfit, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `spbedfit` (tuning `kSpBedFit`), default ON (logic fix).
Source `mods/ts3fixes/src/SpBedFit.cs`, check `Fixes.SpBedFitCheck run|result` (`SpBedFitChecks.cs`).

## The problem

- [verified, decompiled `Lot.GetLotMetrics`] `BedCount` sums `IBed.NumberOfSpots()` over the lot. A crib is not an
  `IBed`; babies and toddlers sleep in cribs, one each (`PutChildInCrib` takes an empty `ICrib`).
- [verified, decompiled `MoveToLargerHouse.IsInLittleHouse`] A household is "in a little house" when
  `BedCount < household.SimDescriptions.Count`. Babies and toddlers count as members but their cribs do not count as
  spots, so a family where every member has a place to sleep becomes a candidate to move to a larger home as soon as
  a baby is born.

## Fix

One swap, `MoveToLargerHouse.IsInLittleHouse`. EA's lot test is kept (a home lot, not a dorm, not an apartment), then:

- little house: bed spots + cribs on the home lot (`Lot.CountObjects<ICrib>()`) < all members.

These are EA's own counts and EA's own operator; there is no margin and no constant of this fix's own. No EA tuning
has a spare-bed value (checked: `MoveToLargerHouse`, `MoveToSmallerHouse`, `Lot`, the household demographics).
`MoveToSmallerHouse.IsInBigHouse` stays EA's (`BedCount > members`): with no margin, the same counts give EA's answer
or, with cribs added, only pick households its target-lot check (beds only) cannot move. The lot choice, the score
multipliers and `Execute` stay EA's. Households still move when they really lack places to sleep; a birth alone no
longer starts a move.

Third-party: simler90's core mod replaces `MoveToSmallerHouse.IsInBigHouse` only; `IsInLittleHouse` is the same IL in
both, so the fix applies either way. Cost: one lot object count per predicate call. Unbounded worlds: nothing tied to
world size.

## Counters

| Slot | Meaning |
|------|---------|
| 37630 | would: the fixed answer differs from EA's, runtime switch off (EA's kept) |
| 37631 | little-house answers changed |
| 37632 | unused (reserved) |
| 37633 | errors (EA's answer kept) |

## Proof status

Forced repro `spbedfit-force`, queue `tools/harness/queues/force-spbedfit-1222.json`. The agent step `spbedfit_force`
picks an NPC household with a crib on its home lot (one with a baby or toddler when there is one), sets the lot's cached
bed count to members - cribs (so bed spots + cribs = members), calls EA's `IsInLittleHouse`, and marks the cache dirty
again so EA recounts the real beds. Off must show EA's answer (true) and `would` 37630 up, on the fixed answer (false)
and 37631 up, errors 37633 at 0. Built from code, not yet run in game.
