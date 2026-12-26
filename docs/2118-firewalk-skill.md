# 2118: the Firewalking skill never changes a firewalk's outcome (firewalkskill)

Status: built from code, default **ON** (EA-intent fix), **not yet run in game**. Switch `firewalkskill`, tuning `kFirewalkSkill`. Counters 28500-28502 (28503 spare, reservation `fixes-28500`, `kCounterSlots` 28504). Found by the 2026-12-22 value-semantics sweep (Roslyn scan of every lerp-like call against its parameter names).

## 1. EA code [verified, decompiled]

- `FirewalkPit+Firewalk.Run` (Island Paradise) picks one of four outcomes (Totally Fail, Fail, Succeed, Totally Succeed) in `PickOutcome`. The weight of each outcome is the sum of three rows: coal temperature (`GetBaseWeights`), traits (`GetTraitWeights`) and skill (`GetSkillWeights`).
- `GetSkillWeights` calls `MathHelpers.LinearInterpolate(kOutcomeWeightsModAtMinSkillLevel[i], kOutcomeWeightsModAtMaxSkillLevel[i], 0f, skill.MaxSkillLevel, skill.SkillLevel)`.
- The signature is `LinearInterpolate(minRange, maxRange, minValue, maxValue, input)`. The two weight rows are in the range slots and the skill span is in the value slots.
- Shipped tuning: min-skill row `4, 3, 2, 1`, max-skill row `1, 2, 3, 4`. The tuning comment says the "actual weight is linearly interpolated between" the two rows. The skill has levels 0 to 2.

| Firewalking level | EA's skill row | intended row |
|---|---|---|
| 0 | 0, 0, 0, 0 | 4, 3, 2, 1 |
| 1 | 0, 0, 0, 0 | 2.5, 2.5, 2.5, 2.5 |
| 2 | 0, 0, 0, 0.67 | 1, 2, 3, 4 |

So a beginner fails no more often than a master. Only the coals and the traits decide; the skill is cosmetic.

## 2. Fix

`FirewalkSkill.cs` swaps `GetSkillWeights`. The hook runs EA's method (it also adds the skill to the Sim, as EA does), then returns `LinearInterpolate(0, MaxSkillLevel, minRow[i], maxRow[i], SkillLevel)`, computed by `FirewalkSkillCore.Weights`. No tuning value changes. A missing or short row, or an error, leaves EA's result.

Gameplay change, stated plainly: beginners now fail more often and masters succeed more often, on every coal temperature. This is the behaviour EA tuned and described. It applies to all Sims, household Sims included, because it is EA's own outcome table made to work.

The hook installs only when `kFirewalkSkill` is True at load. The runtime switch decides per call.

## 3. Counters

- 28500: calls where EA's row differs from the intended row, switch off (EA's row kept).
- 28501: calls answered with the intended row.
- 28502: errors (EA's row kept).

## 4. Checks

- Offline: `node tools/selftest/firewalkskill/run.ts` (the table above, edge levels, wiring by source text, 6 mutants).
- Forced repro `firewalkskill-force` (queue `tools/harness/queues/repro-firewalkskill-1222.json`): the agent step `firewalkskill_force` calls EA's `GetSkillWeights` for the active Sim once per arm through a bound delegate. Off: would 28500 up, EA's row returned. On: fixed 28501 up, the intended row returned. Errors 0. Built, not yet run in game.

## 5. Unbounded worlds

Nothing here depends on the world size.

## 6. Overlap

No NRaas, zoezoe or other third-party code was used. No known mod changes this method.
