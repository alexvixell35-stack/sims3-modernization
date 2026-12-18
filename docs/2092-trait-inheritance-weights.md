# 2092. Inherited trait weights read in the order they are built (`traitweights`)

2026-12-18. Built from code, not yet run in game. Switch `traitweights` (tuning `kTraitWeights`), default off.
Counters 9977-9979, 9980 spare (registry `fixes-9970`). Code: `mods/ts3fixes/src/TraitWeights.cs`, rule `TraitWeightsCore.cs`.

Claim marks: **[verified]** = read in the decompiled game code; **[inferred]** = our reading, not checked in game.

## 1. The bug

- **Where** [verified]: `Genetics.InheritTraits` calls `Genetics.SelectGeneticTrait` for a baby whose average mood is
  below "very positive". It passes the grandparents' and the parents' traits, each split into a positive list and a
  negative list (`AddTraitsToList`: Score < 0 goes to the negative list).
- **The mismatch** [verified]: in the branch that may still take a negative trait (`foundNeg` false), each draw:
  - builds its weight list with `AddWeights(list, positive)` and then `AddWeights(list, negative)`;
  - reads the index from `RandomUtil.GetWeightedIndex` the other way round: index < negative.Count is the negative trait
    at index, else the positive trait at index - negative.Count.
  - So every trait is drawn with another trait's `RandomWeight`.
  - The same method's "random traits" draw (negative, remaining) builds negative first and reads it the same way, which
    shows the intended order.
  - The positive-only branch (`foundNeg` true) builds and reads one list, which is correct.
- **Size** [verified numbers, distribution computed offline]:
  - EA's base-game Traits table (its `RandomWeight` column) has 94 traits with a weight. Positive traits are mostly 15
    or 20. Negative traits are mostly 5, a few 10 or 15, and Evil 2, Hydrophobic 3.
  - Simulation: two parents with 5 traits each, drawn by those weights, 18,366 pairs with both kinds. The first parent
    draw takes a negative trait 12.5% of the time with the weights as tuned, and 29.1% with EA's read. Babies of
    average mood take negative inherited traits more than twice as often as tuned.
  - A positive trait sitting on a low negative-weight slot is also inherited less often than tuned.
  - Expansion traits were not in the table read, so the numbers cover the base game.

## 2. The fix

- Two swaps:
  - `SelectGeneticTrait` records its four pair lists and its `foundNeg` at entry. The values are saved and restored
    around nested calls.
  - `AddWeights`: inside it, the first `AddWeights` of a draw over a grandparent or parent pair (empty list, the pair's
    positive list) adds the pair's negative weights first, then the positive ones. The pair's second call (the
    negative list) is skipped.
- EA's draw, read and lists are unchanged; only the order of the weights matches EA's read.
- Every other `AddWeights` call is EA's: outside `SelectGeneticTrait`, the positive-only branch, and the random-trait
  draw.
- `SelectGeneticTrait` can yield (`AddTraitToBaby`). If another birth's selection ran in between, its lists never match
  the first one's, so that draw falls back to EA's order (no harm).
- Every baby (EA bug fix). Rule and self-check: `TraitWeightsCore`, `tools/selftest/traitweights`.
- Counters: [9977] draws reordered (both lists non-empty), [9978] would reorder (switch off), [9979] errors.

## 3. Test

1. Repro `traitweights-check` (any world) arms the switch and reads the hooks and counters back.
2. Live case: any average-mood birth whose parents or grandparents have both positive and negative traits. Must:
   `would` +1 with the switch off and `reordered` +1 with it on.
3. The distribution change is the offline computation in §1; one birth cannot show it.
