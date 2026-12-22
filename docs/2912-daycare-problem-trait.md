# 2912: Daycare problem-child hidden trait has no trait row (`daycareproblemtrait`)

Status: decompiled, trait and social XML read, built, NOT RUN in game. Branch `fix/daycareproblemtrait`. Counters 30690-30692
(block 30690-30699).

## Bug (verified in code and data)
- The Daycare career's problem-child event (`DaycareChildManagerProblemChild` ctor) calls
  `childSimDesc.TraitManager.AddHiddenElement(TraitNames.DaycareProblemChildHiddenTrait)`; solving it calls `RemoveElement` for it.
- `TraitManager.AddElement` returns false when `GetTraitFromDictionary(guid)` is null. The dictionary is filled only from the trait
  XML rows (`ParseTraitData`), and no row names this trait (the enum value exists, the row does not).
- The social data use the trait: Argue's `AutonomousTraitsEncourage` lists it and social rules test it. With AddHiddenElement failing,
  the problem child never carries it, so that tuned push toward arguing never applies. (The event's own BeDaycareProblemChild motive is
  created separately and is not affected.)

## Fix
`daycareproblemtrait` (tuning `kDaycareProblemTrait`, default ON: EA intent, the data that use the trait are EA's).
- At app startup (ApplyTuned, before saves load, so `Trait.Fixup` of saved Sims finds it) and at each world load, a hidden entry for
  the guid goes into the TraitManager dictionary's own table (the master; `GetTraitFromDictionary` only hands out clones). It is built
  with EA's public Trait ctor as ParseTraitData builds a row with empty columns: no text or icon, no commodity, no listener,
  CasGroup None (so IsHidden), AgeSpeciesVisible None, occults All, BaseGame, intimacy 0 (an empty IntimacyLevel column).
- EA's own AddHiddenElement and RemoveElement then work. A switch turned off at runtime takes the entry out (forced repro).
- Save safety: the trait is saved by guid; if the mod is removed, EA's `Trait.Fixup` drops a trait whose entry is missing.
- All Sims (EA bug fix; no teleport, fake or save format change).

Counters: 30690 entry registered, 30691 would (entry absent or taken out with the switch off), 30692 errors.

## Efficiency
No efficiency change: one dictionary insert per startup and world load.

## Proof
- Self-check `Ts3Fixes.Fixes.DaycareProblemTraitCheck("run")`: decision rows, whose entry is there, EA lookup result.
- Forced repro `daycareproblemtrait-force` (queue `force-daycareproblemtrait-1222.json`): the entry synced to the runtime switch, then
  EA's own AddHiddenElement for an NPC child; off = false (would 30691), on = trait held (fixed 30690), errors 0; undo is EA's
  RemoveElement (the solved path).

## Pre-mortem
- Code enumerating all traits (CAS, random trait rolls) sees a hidden entry with CasGroup None and CanBeLearnedRandomly false, the
  same shape as EA's other hidden traits, so it is not offered or rolled.
- Another mod adding a row for this guid: the fix sees an entry and leaves it.
- Overlap: no ts3fixes switch touches this trait; no NRaas or other third-party code used.
