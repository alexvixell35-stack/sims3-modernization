# 2911. A trait's skill gain share counted twice (traitskilldouble, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `traitskilldouble` (tuning `kTraitSkillDouble`), default ON because it restores
EA's intended behavior. Source `mods/ts3fixes/src/TraitSkillDouble.cs`, check `Fixes.TraitSkillDoubleCheck run|result`
(`TraitSkillDoubleChecks.cs`). Found by the 2026-12-22 deep trait audit (B5). Docs 2900-2929 and counter slots 30400-30799 are
this build wave's; this fix uses docs/2911 and slots 30680-30689.

## EA's code [verified, decompiled]

Two paths add a trait's skill gain share (multiplier - 1) to the saved `SkillManager.mSkillModifiers`:

- trait path: `TraitManager.AddTraitSkillGainModifiers`, called from `AddTraitEffects` (`SimDescription.AddTrait`, university
  graduate and social group traits, the CAS trait add through HudModel), adds it for every linked skill, learned or not.
  `RemoveTraitSkillGainModifiers` takes it back once. `TraitManager.AddElement` alone (CAS, genetics) does not add it.
- skill path: the skill's `OnSkillAddition` (from `SkillManager.AddElement` and `AddAutomaticSkill`) adds it again when the Sim has
  the trait; Logic does it in `LogicSkill.SkillLeveledUp` at level 1 (Genius, Perceptive).

A Sim whose trait came through the trait path and who learns the skill later gets the share twice; removing the trait takes back one.
Example: Artistic (XML 1.25) then Painting: +0.5 instead of +0.25. Pairs on both paths: Artistic (Painting, Guitar, Writing,
Xylophone), Virtuoso (Guitar, Xylophone), Athletic and LycanthropyHuman (Athletic), Charismatic, GreenThumb, Handy, PhotographersEye,
SavvySculptor, Disciplined, Eccentric, Perceptive (Logic), Genius (Mental-category skills with a skill path: Chess, Dominoes,
Hacking, Mooch, Logic), FastPet, AgilePet, HunterPet (cat and dog hunting), LovesTheOutdoors and AnimalLover (WildlifeFriend),
Equestrian. AbsentMinded's share is 0 with the shipped XML. Trait path only (no double): Brooding, BotFan, AvantGarde, LovesToSwim.

Excluded from the take-back: HatesJumpingPet (EA's trait path adds with the wrong sign, docs/2021) and LazyHorse (lazyracing,
docs/2038). They still take part in the sum so the decomposition stays exact.

## Fix

At the source, when a skill is first added (`AddElement`, `AddAutomaticSkill`): the Sim's modifier for it is read before EA's add.
The Sim's trait-path shares on that skill are listed; if exactly one choice of "which of these traits' trait path ran" sums to the
read value (within 1e-4), the skill-path shares of those traits are taken back right after EA's add (EA's own
`ChangeSkillGainModifier`). Each trait x skill pair then counts once and the later trait removal balances. A read value of 0 means the
trait path never ran (CAS / genetics trait): EA's single add is kept (counted as single). Any other value (a temporary, a level-up
share, a third-party change mixed in, or two traits with the same share where only one ran) is ambiguous: EA's result is kept and
counted. For Logic the answer is kept from the add to the level-1 level-up, where EA adds the share.

No load repair: a saved sum cannot be split safely into trait shares, temporaries, Logic level-up shares, leaks and other mods'
changes, so a double already in a save stays (an exact-2x load heuristic is a lead, not built). Temporary modifiers are never
touched: only the share EA just added is taken back. No multiplier or tuning value changes. All Sims, household included (EA bug
fix, nothing faked, no save data of ours).

Overlap: NRaas Overwatch `CleanupSkillModifiers` rewrites the same saved field (flag only). lovestoswimscuba (TraitScan.cs) hooks
`RemoveTraitSkillGainModifiers`, a different method. trainboost (docs/569) and computerwhizchess (docs/2910) change temporary
modifiers through `ChangeSkillGainModifier`; this fix reads before and acts after EA's add only.

## Counters

| Slot | Meaning |
|------|---------|
| 30680 | trait share taken back after a skill add |
| 30681 | would (switch off) |
| 30682 | single: trait path never ran, EA's add kept |
| 30683 | ambiguous: EA's result kept |
| 30684 | errors |
| 30685-30689 | spare |

## Proof status

Forced repro `traitskilldouble-force`, queue `tools/harness/queues/force-traitskilldouble-1222.json`: an NPC without Painting gets
Artistic the way `AddTrait` does it for skills (TraitManager.AddElement + EA's AddTraitSkillGainModifiers), then EA's
`SkillManager.AddElement(Painting)`. Off: Painting +0.5, would 30681, verdict BROKEN. On: +0.25, fixed 30680, verdict FIXED. Errors 0.
Built from code, not yet run in game.

## Efficiency

No efficiency change: `AddToCategoryGainModifier` (the Genius scan over all skills) and the skill adds run only on a trait or skill
add, not per tick; the hooks add a few dictionary reads per skill add.
