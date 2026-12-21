# 2070: Gatherer trait's gem cut quality bonus is dropped on both normal cut paths

2026-12-15. Static: decompiled game code (simler90's core; vanilla has the same calls). In game: forced probe PASS (ball-1214l17, 2026-12-15). The shipped tuning has GathererTraitGemCutQualityModifier = 5 (code default 1), added to the cut multiplier as in EA's own CutGemWithRandomCut path: an Emerald cut (x1.25) is worth x6.25 for a Gatherer, x1.25 for others.

Switches (default on): `gemcutgatherer` + `gemcutgathererhh` (EA bug, so household Sims too). Code: `mods/ts3fixes/src/GemFix1215.cs`, rules in
`GemFix1215Core.cs`, self-check `tools/selftest/gemfix1215`, status op `GemFix1215Check`. No counters, nothing saved.

**gemcutgatherer** [verified]. `Gem.CutGem(CutData data, Sim actor)` stores `(int)(Cost * multiplier)` and adds
`TraitTuning.GathererTraitGemCutQualityModifier` to the multiplier only when `actor` has `GathererTrait`. Callers (all of them, `CutGem(CutData, Sim)` is private):
`CutWithMachine.UpdateGemsGeoState` (the machine's animation handler) passes `null`, `GetCut.MailedSuccesfully` (the mail cut) passes `null`, `CutGemWithRandomCut(actor)`
(TreasureComponent, Wardrobe) passes the actor. The cutter is known in both null cases (`Actor`), so the bonus never applies to a Gatherer who cuts a gem herself.
`CutGem(string)` (inventing, collection displays) has no actor by design.
Hook: pre-hooks on the two callers register the cutting Sim in one static slot (neither yields between its start and `CutGem`; a `finally` releases it).
A hook on `CutGem(CutData, Sim)` with `actor == null` and a registered Gatherer reads `Cost` before EA's body (`Cost` returns the stored cost, so it must be the uncut one),
lets EA run, then stores `(int)(before * (Multiplier + modifier))`, exactly EA's actor branch. Cost when nobody cuts: one null check per `CutGem`.
Not touched: the `UpdateGemRecords` journal value (`gem.Value * Multiplier`). If the tuned modifier is 0 the bug has no effect and the hook does nothing.
If a swap is refused the status op (`missed=`) shows it and EA's behaviour stays.

## Proof
Forced repro `gemcutgatherer-force`, queue `tools/harness/queues/force-pr1142-1221.json`. The agent step `gemcutgatherer_force` runs EA's mail cut
(`GetCut.MailedSuccesfully`) for an NPC Gatherer with the switch off, then on. Counters 24080-24084: would (switch off, EA's cost kept),
cost set (NPC), cost set (household Sim), errors, cutters registered. `GemFix1215Check("result")` writes one line to ts3native.log.
Built from code, not yet run in game.
