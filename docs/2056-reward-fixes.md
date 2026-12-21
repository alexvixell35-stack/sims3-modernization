# 2056: three EA reward / relationship bugs (Office Hero side, reward refund, Long Distance Friend learn)

2026-12-15. Static: decompiled game code (simler90's core; vanilla has the same calls). Built, not run in game.

Switches (all default on, each with a `...hh` twin on, EA bugs so household Sims too): `officeheroboth`, `rewardrefund`,
`longdistancelearn`. Code: `mods/ts3fixes/src/RewardFix1215.cs`, rules in `RewardFix1215Core.cs`, self-check
`tools/selftest/rwdfix1215`, status op `RewardFix1215Check`. Counters 23800-23808 (would / fixed / errors per fix), nothing saved.

1. **officeheroboth** [verified]. `LongTermRelationship.UpdateLiking(float)` scales the change by `OfficeHeroRelationshipMultiplier` (gain) or `...MultiplierLoss` (loss) only when Sim A has Office Hero and A's `Occupation.Coworkers` holds B; the Shy and Diva checks right below test both sides. A / B order inside a Relationship is arbitrary, so a hero gets the bonus with about half its coworkers. Pre-hook: when B (not A) is a hero whose Coworkers hold A, and EA's own A-side rule does not fire, the change is multiplied by EA's multiplier with EA's sign rule before EA's method (a pair of heroes still gets one multiplier, as in EA). Relation to `ltrgainloss` (docs/2026, SocialRel.cs, a separate branch): that hook divides a loss by the Nurturing / Super Nanny / room-set gain factor and never touches the hero rule; both only multiply or divide the change, so they commute and nothing is applied twice whichever order the swapped hooks chain in. Decided against extending that hook's arithmetic: it lives on another branch and the hero factor has no relation to the gain factor.
2. **rewardrefund** [verified]. `TraitManager.RemoveElement` refunds a removed reward trait's `Score` through `SimDescription.IncrementLifetimeHappiness`, which under `HappilyEverAfter` multiplies by `kHappilyEverAfterMultiple` (2) and adds to both `mLifetimeHappiness` and `mSpendableHappiness`. Swapping a conflicting reward trait (HudModel) can profit, and the lifetime total (a stat) grows by a refund. Around EA's call the hook keeps the two values, and when EA refunded anything puts lifetime back and sets spendable to the old value plus `Score` once. EA's selectable gate (`IsSelectable`, no edit-in-game mode) stays EA's. The `OnLifetimeHappinessChanged` event EA raised already ran with the inflated values; it is not raised again.
3. **longdistancelearn** [verified]. `Relationship.DecayAll` does `continue` for an outer Sim with Long Distance Friend before its pair loop, which also skips `LearnInfoAboutEachOther` for the household / blood-relative pairs the Sim owns (lower id; the higher-id case still learns in the other Sim's turn). A post-hook on `SocialComponent.RelationshipDecay` (the daily alarm that calls `DecayAll`, and the method `easpreaddecay` replaces, so it covers both) walks only the Long Distance Friend Sims' pairs and runs EA's `LearnInfoAboutEachOther` under EA's condition. No decay. EA's `DecayAll` is not run.

## Proof status

Forced repros `officeheroboth-force`, `rewardrefund-force` and `longdistancelearn-force`, queue
`tools/harness/queues/force-pr1135-1221.json`. Agent steps `officeheroboth_force`, `rewardrefund_force` and
`longdistancelearn_force` (ForceRewards1215Handlers.cs) build each case, run EA's call off then on, and read a verdict.
Off must count `would` (23800 / 23803 / 23806), on `fixed` (23801 / 23804 / 23807), errors (23802 / 23805 / 23808) stay 0;
`RewardFix1215Check "result <switch>"` logs that line. The longdistancelearn case runs the fix's walk (`learnpass`), not EA's
town-wide DecayAll. Built from code, not yet run in game.
