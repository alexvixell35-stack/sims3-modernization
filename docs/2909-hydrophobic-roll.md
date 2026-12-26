# 2909: Hydrophobic is never rolled for a Sim with no occult (`hydrophobicroll`)

Status: decompiled and trait XML read, built, NOT RUN in game. Branch `fix/hydrophobicroll`. Counters 30650-30652 (block 30650-30659).

## Bug (verified in code and data)
- `Trait.TraitValidForSimOccultType(SimDescription)` returns false when
  `OccultAvailabiltiyFlag != uint.MaxValue && (OccultAvailabiltiyFlag & simDes.OccultManager.CurrentOccultTypes) == 0`.
- `ParserFunctions.ParseOccultTypes` reads the row's `OccultsTypesValidForTrait`; the trait XML's default row says `All`
  (uint.MaxValue), so traits without the column pass every Sim.
- Six rows name occults. Five are single-occult reward traits (WerewolfAlphaDog: Werewolf, WitchMagicHands: Witch, FairyQueen:
  Fairy, SuperVampire: Vampire, PermaMermaid: Mermaid); there "the Sim must be that occult" is right.
- Hydrophobic lists eleven occults: every occult but Mermaid, Robot, TimeTraveler and ImaginaryDoll. The list is meant as "not for
  mermaids", but the test makes it "only for Sims that are one of these occults". A Sim with no occult has CurrentOccultTypes 0 and
  never passes.
- Callers: `AgingManager.GetValidTraits` (age-up trait choice, random age-up traits, Butler, Proprietor, adoption),
  `TraitManager.AddRandomTrait` (service NPCs, clones, SimBots ...), `RandomizeTraitsDuringGameplay`,
  `AddReplaceTraitDuringGameplay`. CAS does not call it and offers Hydrophobic to every human, so EA meant it for normal Sims.
- Effect: outside CAS and genetics, ordinary Sims never get Hydrophobic at age-up or from random trait rolls.

## Fix
`hydrophobicroll` (tuning `kHydrophobicRoll`, default ON: it restores EA's intent). Hook on
`Trait.TraitValidForSimOccultType`, installed only when the switch is on at load (ApplyTuned). When EA's answer is false, the trait's
list names two or more occults and the Sim has no occult at all (CurrentOccultTypes 0), the answer is true. Unchanged: EA's true
answers, "All" traits, single-occult reward traits, and every Sim with an occult (a mermaid still cannot get Hydrophobic). All Sims:
an EA bug fix with no teleport, fake or save change.

Counters: 30650 accepted (fixed), 30651 would (runtime switch off: EA's false kept), 30652 errors.

## Siblings
The shape "occult list as a requirement" has one multi-occult row (Hydrophobic). Pet and horse traits use AgeSpeciesVisible, not this
column. The check's `run` lists every dictionary trait with two or more occults, so a store or mod row of the same shape shows up.

## Efficiency
No efficiency change: `TraitValidForSimOccultType` runs only inside age-up and random trait rolls (a few hundred cheap calls per roll,
no clones: GetValidTraits walks the dictionary masters).

## Proof
- Self-check `Ts3Fixes.Fixes.HydrophobicRollCheck("run")`: decision rows and the dictionary's multi-occult rows.
- Forced repro `hydrophobicroll-force` (queue `tools/harness/queues/force-hydrophobicroll-1222.json`): a human NPC with no occult;
  EA's own TraitValidForSimOccultType on the dictionary's Hydrophobic entry plus EA's GetValidTraits; off = refused (would 30651),
  on = valid (fixed 30650), errors 0, switch read back.

## Pre-mortem
- A mod that gives normal Sims an occult-like flag in CurrentOccultTypes keeps EA's answer (no change).
- Hydrophobic conflicts with LovesToSwim etc. are still enforced by EA's IsInvalidTraitToAdd / conflict checks after this test.
- Overlap: mermaidhydrophobic (docs/2025, fix/simbot-water-1213) removes Hydrophobic from new mermaids; this fix keeps mermaids
  excluded, so the two agree. No NRaas or other third-party code used.
