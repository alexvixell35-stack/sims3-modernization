# 5001: rhtrybaby, rabbit-hole Try for Baby rolls twice and skips ShouldImpregnate (2026-12-22)

Status: built from code, not yet run in game. Switch `rhtrybaby` (tuning `kRhTryBaby`), **default ON** (restores EA's
intended Try for Baby rules). Counters 43610-43619. Files: `mods/ts3fixes/src/RhTryBaby.cs`, `RhTryBabyChecks.cs`,
agent step `rhtrybaby_force`, repro `rhtrybaby-force`, queue `tools/harness/queues/force-rhtrybaby-1222.json`.

## Cause [verified, decompiled 1.67]

- `RabbitHole.WooHooInRabbitHoleWithBase<T>.Run` sets `IsGettingItOn`, `WooHooer`, `WooHooee` and `RomanticType` on
  **both** Sims' current visit instances (`VisitRabbitHoleBase<T>`).
- `VisitRabbitHoleBase<T>.InRabbitHole` runs the visit loop, calls `EndCommodityUpdates(flag)`, does the first-WooHoo,
  kiss and LTR work only when `Actor == WooHooer`, and then, outside that block, rolls
  `RomanticType == TryForBaby && RandomChance(VisitTryForBabySuccessRate)` -> `Pregnancy.Start(WooHooer, WooHooee)`.
- So both instances roll: at the shipped 50% the chance is about 75% (the second `Start` is refused once pregnant).
  `Pregnancy.Start` is called directly, so none of `Pregnancy.ShouldImpregnate`'s gates apply (due to age up, vampire
  bite, transformed, EP11 bot, university world), nor its bonuses (fertility treatment, Twinkle in the Eye, Wished for a
  Large Family, Magic in the Air, full moon).
- EA intent: `ResortTower.WooHooInResortTower`, the same kind of rabbit-hole WooHoo, rolls once on the master through
  `ShouldImpregnate(Actor, mWooHooee, kTryForBabySuccessRate)`. All 25 `ShouldImpregnate` / `Pregnancy.Start` sites were
  swept; this is the only unguarded one. Classes using the base: `RabbitHole.VisitRabbitHole`,
  `EiffelTower.TakeElevatorToTop`.

## Fix

No generic method is swapped. `InteractionInstance.EndCommodityUpdates(bool)` is the last call EA makes on the visit
instance before its roll; the swap (which chains with facilityplan's swap of the same method) runs EA's body, then, for
a `VisitRabbitHole` / `TakeElevatorToTop` instance getting it on as TryForBaby:
- sets its `RomanticType` to WooHoo, so EA's roll on the next line skips it. TryForBaby and WooHoo take the same
  first-WooHoo and WooHoo-bit paths above the roll, and nothing else reads the field;
- on the WooHooer's instance only, rolls once EA's way: `ShouldImpregnate(WooHooer, WooHooee,
  VisitTryForBabySuccessRate) && Pregnancy.Start`. Same tuning value.

Other interactions pay one type test at their end. Player orders are not changed: the Try for Baby still runs; only the
conception roll follows EA's rules.

Overlap: neither `InRabbitHole` nor `EndCommodityUpdates` is in simler90's UPDATE242 method diff
(docs/data/mod-method-diff.csv).

## Counters

| slot | meaning |
|---|---|
| 43610 | a visit instance whose unguarded roll was replaced (on) |
| 43611 | would: the partner instance's second roll, runtime switch off |
| 43612 | errors |
| 43613 | conceived through ShouldImpregnate |
| 43614 | refused by ShouldImpregnate |

## Proof status

Not run in game yet. Forced repro `rhtrybaby-force`: two NPC visit instances are built from a rabbit hole's own
VisitRabbitHole definition and set as the start interaction sets them; EA's `EndCommodityUpdates(true)` runs on both;
"RomanticType still TryForBaby" is exactly "EA's next line rolls". Off: 2 rolls left, would up, BROKEN. On: 0 left,
fixed +2, one ShouldImpregnate roll, FIXED. The cleanup clears a pregnancy the on arm's roll started.
