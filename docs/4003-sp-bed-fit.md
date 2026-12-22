# 4003. Story moves and bed counting (spbedfit, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `spbedfit` (tuning `kSpBedFit`), default ON (logic fix).
Source `mods/ts3fixes/src/SpBedFit.cs`, check `Fixes.SpBedFitCheck run|result` (`SpBedFitChecks.cs`).

## The problem

- [verified, decompiled `Lot.GetLotMetrics`] `BedCount` sums `IBed.NumberOfSpots()` over the lot. A crib is not an
  `IBed`; babies and toddlers sleep in cribs.
- [verified, decompiled `MoveToLargerHouse.IsInLittleHouse`] A household is "in a little house" when
  `BedCount < household.SimDescriptions.Count`. Babies and toddlers count, so a family whose every bed sleeper has a
  bed becomes a candidate to move to a larger home as soon as a baby is born.
- [verified, decompiled `MoveToSmallerHouse.IsInBigHouse`] A household is "in a big house" when
  `BedCount > SimDescriptions.Count`: one spare spot (a guest bed, a double bed for a single Sim) is enough.
  `MoveToLargerHouse` takes any free lot with more spots than the current one, so a family that just moved up is at once
  a candidate to move back down; the two actions can trade the same household back and forth.
- This reads as a shortcut (one count for both tests), not a design choice: EA's own target check for a smaller home
  already asks the new lot to fit every member.

## Fix

Swaps of the two predicates (`IsInLittleHouse`, `IsInBigHouse`). EA's lot test is kept (a home lot, not a dorm, not an
apartment), then:

- little house: bed spots < members child and older (the Sims who sleep in a bed);
- big house: bed spots >= all members + 2 (babies and toddlers count here: they will need a bed, and EA's target check
  for the smaller home counts them too). The 2 is this fix's own constant, not EA tuning.

The lot choice, the score multipliers and `Execute` stay EA's. No EA tuning value changes. Households still move
when they really lack beds or have plenty to spare; births and a single guest bed no longer start a move.

Third-party: simler90's core mod replaces `MoveToSmallerHouse.IsInBigHouse` with its own rule. When its assembly is the
loaded one, that method is not swapped and the big-house part has no effect; the little-house part (the same IL in both)
applies. Cost: one pass over the household's members per predicate call. Unbounded worlds: nothing tied to world size.

## Counters

| Slot | Meaning |
|------|---------|
| 37630 | would: the fixed answer differs from EA's, runtime switch off (EA's kept) |
| 37631 | little-house answers changed |
| 37632 | big-house answers changed |
| 37633 | errors (EA's answer kept) |

## Proof status

Forced repro `spbedfit-force`, queue `tools/harness/queues/force-spbedfit-1222.json`. The agent step `spbedfit_force`
picks an NPC household (one with a baby or toddler when there is one), sets its home lot's cached bed count to the counts
that separate the rules (bed sleepers for the little test, members + 1 for the big test), calls EA's two predicates, and
marks the cache dirty again so EA recounts the real beds. Off must show EA's answers (true) and `would` 37630 up, on the
fixed answers (false) and 37631 / 37632 up, errors 37633 at 0. Built from code, not yet run in game.
