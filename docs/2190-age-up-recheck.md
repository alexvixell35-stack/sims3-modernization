# 2190: age-up and old-age alarms re-check the age (`ageuprecheck`, `ageuprecheckhh`)

Status: built 2026-12-19 from decompiled code, default off, not yet run in game. Counters 11600-11604.

## Bug [verified, decompiled]

- `AgingManager.DayPassedCallback` (00:06 each day) arms `AgingState.AgeTransitionWithoutCakeAlarm` only when
  `SimIsOldEnoughToTransition` says the stage is over: a repeating alarm the same evening for a child, teen, young adult
  or adult (aging without a cake), or a 12-24 h alarm for an elder past the elder minimum (death of old age).
- The callback (`AgingState.AgeTransitionWithoutCakeCallback` -> `AgingManager.AgeTransitionWithoutCake` ->
  `AgeUp.Execute` or `Sim.Kill`) never looks at the age again.
- EA's rewinds can land between the two: Ambrosia (`ResetAndExtendAgingStage`), gourmet food, Blessed sarcophagus sleep,
  mud bath and lemonade (`ExtendAgingState`), and the Fountain of Youth (writes `AgingYearsSinceLastAgeTransition`). None of
  them cancels the armed alarm, so the Sim still ages up that evening; the transition then sets the progress to 0 and the
  rewind is lost. An elder fed Ambrosia after the death alarm was armed still dies of old age.
- EA's intent: life fruit (`Ingredient.LifeFruitEatEffects`) calls `CancelAgingAlarmsForSim` before it extends the stage,
  so a rewind is meant to stop the day's transition. The other paths miss that call.

Player view: "I gave her Ambrosia on her birthday and she aged up anyway", or a grandparent fed Ambrosia who dies hours later.

## Fix

`AgeUpRecheck.cs` swaps `AgingState.AgeTransitionWithoutCakeCallback`. When the alarm fires and aging is on, the Sim is
stale if its progress (`AgingYearsSinceLastAgeTransition`) is below `GetCurrentAgingStageLength` (child to adult) or below
the elder minimum plus extension (`MinimumElderLifeSpanInSimDays`, EA's own first test in `SimIsCloseToAging`). Then EA's
`CancelAgingAlarmsForSim` runs (as life fruit does) and the transition is skipped; the next `DayPassedCallback` arms a new
alarm when the Sim is old enough again. Anything else runs EA's body unchanged: no manager or description, EA's undefined
progress `-1`, NaN, a reflection miss, an exception.

The cancelled alarms are saved data, so household, selected and unknown-scope Sims need `ageuprecheckhh` (AGENTS.md
household rule); `ageuprecheck` covers the rest. No EA tuning is read or changed.

## Counters

| Slot | Meaning |
| --- | --- |
| 11600 | stale transitions skipped (non-household) |
| 11601 | stale transitions skipped (household, `ageuprecheckhh`) |
| 11602 | household Sim left to EA (`ageuprecheckhh` off) |
| 11603 | errors (EA's callback ran) |
| 11604 | stale transitions seen with both switches off (EA ages or kills the Sim) |

## Check

Repro `age-up-recheck` (tools/harness/repros.json): `Ts3Fixes.Fixes.AgeUpRecheckCheck run` evaluates the decision for
NPC and household Sims with controls and the stale test, plus a live count of armed and stale alarms; off says BROKEN,
on says FIXED. A live proof needs a Sim fed Ambrosia after 00:06 on its birthday: counter 11604 (off) or 11600/11601 (on).

## Overlap

Not checked against NRaas StoryProgression or MasterController source (no lead found there); simler90's core edits
`ResetAndExtendAgingStage` and `DayPassedCallback` (docs/data/mod-method-diff.csv) but not this callback. Untouched by
open PRs (checked 2026-12-19, including the life-stage set in docs/2037).
