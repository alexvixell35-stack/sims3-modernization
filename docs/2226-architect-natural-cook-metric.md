# 2226: Architect renovation, Natural Cook clients score stoves at the food-prep points (`designercookmetric`)

Status: built from code, not yet run in game. Default off.

## Bug [verified, IL]
`InteriorDesigner+Renovation.Metric_Trait_NaturalCook` (Ambitions, Architect profession) scores a renovation for a client with
the Natural Cook trait as

    CalculateMetricPointsForTypeExcludingCheapObjects(typeof(IFoodPrepObject),   kMetricNaturalCookPointsAwardedPerNonCheapFoodPrepObject)
  + CalculateMetricPointsForTypeExcludingCheapObjects(typeof(ICookingAppliance), kMetricNaturalCookPointsAwardedPerNonCheapFoodPrepObject)

The second call passes the food-prep tunable again (IL_0020 `ldsfld ...PerNonCheapFoodPrepObject`, checked with ilspycmd).
EA's XML sets `kMetricNaturalCookPointsAwardedPerNonCheapCookingAppliance` to 100 ("Metric Points added per non-cheap cooking
appliance") and the food-prep one to 50; the cooking-appliance field is read nowhere in the game's code. Every non-cheap stove,
microwave or grill a Natural Cook client gets earns half the points EA tuned. Stoves are not `IFoodPrepObject`, so they are counted
once, by the second call only.

Player view: an Architect who fills a Natural Cook client's kitchen with good stoves gets a lower renovation score than the
tuning intends; the client's rating of the job is lower.

Found by the new semgrep shape `same-tunable-two-kinds` (two calls of one helper with different object kinds and the same
tunable; added to `tools/static/ea-shapes-1219.semgrep.yml` on `tools/ea-shapes-1219`). Over all decompiled gameplay code it
hits only this site.

## Fix
`DesignerCookMetric.cs` swaps `Metric_Trait_NaturalCook` (only when `designercookmetric` is on at load; the method is reached only
through EA's reflection lookup `Renovation.GetTraitMetricMethod`). The hook makes EA's same two helper calls, with the
cooking-appliance tunable on the second. No tuning value changes. No teleport, fake or save change, so it applies to every
renovation (CLAUDE.md household rule).

Counters 12200-12203 (block 12200-12249 reserved, `fixes-12200`): computed with the fix / left to EA / errors (EA's method used) /
metrics the fix changed. Self-check: `tools/selftest/designercookmetric` (EA's points as the mutant). Live check: `designercookmetric`
in CheckLiveMap.

## Proof needed
An Architect job for a Natural Cook client: buy one non-cheap stove, read the metric off/on (EA +50 per stove, fixed +100), counter
12203 > 0.

## Forced repro (2026-12-21)

Queue `tools/harness/queues/force-pr1248-1221.json`, repro `designercookmetric-force`. The agent step `designercook_force`
builds a Renovation with EA's private constructor whose action list holds one bought, moved non-cheap cooking appliance
from the world, then calls EA's `Metric_Trait_NaturalCook` once per arm. Off: EA's score uses the food-prep points (would
12201). On: the cooking-appliance points (fixed 12200, changed 12203). `DesignerCookMetricCheck("result")` logs the line.
Built from code, not yet run in game.
