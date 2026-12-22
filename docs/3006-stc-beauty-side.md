# 3006. Amorous short-term context: which Sim's genie "Beauty" wish counts (`stcbeautyside`, RISK)

Written 2026-12-22, built from the decompiled code, not yet run in game. Switch `stcbeautyside` (tuning `kStcBeautySide`), **default OFF** (RISK: EA's intent is not provable). Counters 31644-31646. Repro `stcbeautyside-force`, queue `tools/harness/queues/force-stcbeautyside-1222.json`.

## 1. What EA does [verified, decompiled]

`ShortTermContext.Update(SimDescription perceivedSim, SimDescription perceivingSim, CommodityTypes commodity, float amount)`, Amorous case, scales the amount by three multipliers:

| Multiplier | Read from |
|---|---|
| Don Juan reputation (`RomanceVisibilityState.kStcUpdateMultiplerForAmorousContexts`, positive amounts only) | perceived Sim |
| Irresistible trait (`TraitTuning.STCUpdateMultiplerIrresistibleTrait`) | perceived Sim |
| Genie wish "Beauty", hidden trait `WishedForBeauty` (`OccultGenie.kStcUpdateMultiplerForAmorousContextsFromWishForBeauty`, 1.4) | **perceiving** Sim |

The update is stored for the perceived Sim. Don Juan and Irresistible make flirting with a Sim land better; the Beauty wish, granted to make a Sim beautiful, instead makes that Sim's own perception of others' flirts land better. The tuning comment ("If sims has wish for beauty and he/she has an STC update in Amorous context") can be read either way, so this is marked RISK and ships off. The effect is small: most callers update both directions, and the later update wins.

## 2. Fix (switch on)

A hook on that `Update` overload (only when the switch is on at load) pre-scales the amount so EA's body ends at the result for the perceived Sim: only the perceiving Sim has the trait -> amount / m (EA multiplies it back); only the perceived Sim has it -> amount x m; both or neither -> unchanged. A multiplier of 0 or not finite is left to EA. EA's body runs unchanged. Pure rule `SbsAmount`, tested for all four trait cases by `Fixes.StcBeautySideCheck("run")`.

Gameplay change (switch on): a Sim with the genie Beauty wish gets the 1.4x bonus when others flirt with it, not when it is the one perceiving.

## 3. Counters and repro

31644 would (Amorous update with exactly one Sim holding the wish, runtime switch off), 31645 fixed (amount moved), 31646 errors. Repro `stcbeautyside-force`: the agent step `stcbeautyside_force` makes three Amorous +10 updates through EA's public `Set` / `Update` on a real pair (neither / perceived / perceiving Sim with the hidden trait, added with EA's `AddHiddenElement` as the genie does and removed after; the pair's Amorous value is put back) and compares each with the plain one. Off: BROKEN (perceiving counts); on: FIXED (perceived counts). The package must be built with `build-fixes.ts --on kStcBeautySide`.

## 4. Siblings

The other `ShortTermContext` methods and `Conversation` STC callers read no per-Sim attractiveness multiplier (lead B2 notes, ShortTermContext.cs read in full). None found.
