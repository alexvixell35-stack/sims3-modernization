# 2480. Conflicting-trait discouragement in autonomy (discouragetrait, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `discouragetrait` (tuning `kDiscourageTrait`), default ON because it restores EA's intended behavior. Source
`mods/ts3fixes/src/DiscourageTrait.cs`, check `Fixes.DiscourageTraitCheck run|result` (`DiscourageTraitChecks.cs`).

**This switch turns on behavior EA tuned but never wired up.** With it on, autonomy scores change for Sims whose traits
conflict with a trait an interaction feeds (for example, Slob Sims and cleaning).

## What EA left unwired

- [verified, decompiled `Sims3.Gameplay.Autonomy.InteractionScorer`] `kDiscourageTraitScore` is a public tunable, -50 in
  code and -50 in the shipped tuning. Its tuning comment says the value is added to the score of an interaction that
  outputs to a trait conflicting with one the Sim has, and gives the example that Slob Sims should not want to choose
  interactions that output the Neat trait commodity on their own.
- [verified, decompiled tree, whole-tree search] nothing reads the field.
- [verified] `InteractionScorer.ScoreList` (the output side of `Tradeoff.GetScore`) keeps only the best positive trait
  output and the most negative trait `ConstantChange`. It never checks the output trait against the Sim's own traits.
- [verified, extracted interaction tuning, not committed] 96 interaction tunings raise `TraitNeat`; only 12 of them carry
  an `ExcludingTrait` of Slob. On the other 84, a Slob scores like a trait-neutral Sim. The same holds for every conflicting
  pair (Neat/Slob, Couch Potato/Athletic, ...).

## Fix

A swap of `InteractionScorer.ScoreList` (method-body swap with an original stub, as the other ts3fixes hooks). After EA's
score, when the side is the output side and one output raises a trait commodity (`CommodityTest.IsTrait`,
`ConstantChange > 0`) whose trait (EA's `Trait.GetTraitFromCommodity`) conflicts with one of the actor's own traits (EA's
`TraitManager.DoTraitsConflict(own, output)`, the order EA's `GetConflictingTraitsWithCurrentTraits` uses), the hook adds
`InteractionScorer.kDiscourageTraitScore` once. It reads EA's value at use; no EA tuning value changes.

- Once per interaction: one `ScoreList` call per scored interaction (`Autonomy.CalculateScoreForObjectInteraction`), and
  the penalty is added once however many outputs conflict.
- Where: in the output score, before EA's route-time multiplier, which is where the tuning comment puts it ("add to the
  score of an interaction").
- Autonomy only [verified]: `ScoreList` has one caller, `Tradeoff.GetScore`, called only from
  `CalculateScoreForObjectInteraction`; that runs from `InteractionObjectPair.CalculateScore` (Autonomous priority) and
  from meta/score overrides inside autonomy. A direct player order is never scored, so it is unchanged.
- Scope: all Sims, household included. This is a scoring change, not a teleport, a fake or a save change (CLAUDE.md,
  docs/1024).
- Cost: the hook goes in only when the switch is on at load. Per call it first walks the output list for a raised trait
  commodity (most tradeoffs have none) before it looks at the Sim's traits.
- Unbounded worlds: per-call work on the interaction's own outputs and the Sim's traits; nothing tied to world size.

## Counters

| Slot | Meaning |
|------|---------|
| 13110 | penalty added, NPC |
| 13111 | penalty added, household or selected Sim |
| 13112 | errors (EA's score kept) |
| 14000 | would: a conflict seen with the runtime switch off (EA's score kept) |

## Proof status

Forced repro `discouragetrait-force`, queue `tools/harness/queues/force-discouragetrait-1221.json`. The agent step
`discouragetrait_force` scores one TraitNeat output with EA's ScoreList for an NPC with a Neat-conflicting trait, off then on.
Off must show `would` 14000 counting up, on `fixed` 13110, errors 13112 at 0; `DiscourageTraitCheck result` logs that line.
Built from code, not yet run in game.
