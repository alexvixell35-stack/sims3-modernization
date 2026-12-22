# 2913: Random trait rolls ignore "not learnable at random"; trait conflict test without clones (`randomtraitflag`, `traitlookupfast`)

Status: decompiled and trait XML read, built, NOT RUN in game. Branch `fix/traitlogic`. Counters 30700-30707 (block 30700-30709).

## 1. `randomtraitflag` (EA intent, default ON)
- `TraitManager.AddRandomTrait(int, bool)` and `RandomizeTraitsDuringGameplay(int)` pick from every visible dictionary trait valid for
  the Sim's age, species and occult, skip conflicts, and never read `Trait.CanBeLearnedRandomly`. Callers: random trait gifts, the
  trait-randomizing potion, generated townies, service Sims, clones and SimBots.
- `Genetics.AssignTraits` and `GeneticsPet.AssignTraits` honour the flag. EA's trait XML marks it false on NoSenseOfHumor, Shy,
  SupernaturalFan / Skeptic, Brooding, Gatherer, Proper, LovesToSwim, Sailor, BotFan, Unstable and the Pets pet traits, so these
  traits are meant to come only from CAS, the age-up choice or other explicit paths.
- Fix: while one of the two roll methods runs for a Sim (the scope `TrsGiftHook` in TraitScan.cs already opens; those hooks are always
  installed by `ApplyTraitScan`), `TraitManager.IsConflictingTrait` answers true for a trait whose `CanBeLearnedRandomly` is false on that
  Sim's manager. EA's loop then skips it and draws the next one. CAS, the player's picks, the age-up choice and every other trait add are
  outside the scope. No existing trait changes.
- Result differs from EA: gift and generated Sims no longer roll the flagged traits. Applies to all Sims (same rule EA's genetics uses).
- Counters: 30700 refused, 30701 would (switch off), 30702 errors.

## 2. `traitlookupfast` (efficiency, exact, default ON)
- `TraitManager.DoTraitsConflict(t1, t2)` (every `IsConflictingTrait` over a Sim's traits, `GetDictionaryConflictingTraits`,
  relationship and MiniSimDescription checks) clones both traits with `GetTraitFromDictionary` (`Trait.Clone`: a new Trait that copies
  the non-persistable struct) only to read `AdditionalSetNumbers` and `IsSet`, which read the same array in the clone and the master.
- Hook: the same body on the dictionary's own entries (`GenericManager<TraitNames, Trait, Trait>.sDictionary`, `Dictionary<ulong,
  Trait>`). Same arrays, so the same answer, without two allocations per call. Every 256th call also runs EA's original and compares;
  a mismatch is counted and EA's answer used. Household Sims get identical results.
- Not applied to `GetDictionaryConflictingTraits` (it compares trait objects by reference).
- Counters: 30703 fast answers, 30704 shadow compares, 30705 mismatches, 30706 errors, 30707 would (switch off).

## Not built from the trait improvement list
- I2 Sailor draw: no ITUN advertises TraitSailor; a draw would need an invented advertiser value (docs/2908).
- I3 temporary skill modifiers lost on reset: traitskilldouble (docs/2911) rejects a load repair (the saved sum cannot tell temporaries
  apart); the computer chess leak is fixed at the source by computerwhizchess (docs/2910).
- I5 `mHasAnyPreferredGenres` stays true after the genre trait is removed: its only reader (`Book` fun) then asks `PrefersGenre`, which
  answers false; no gameplay effect, so not fixed.
- I6 Computer Whiz tuned multiplier: `chessbonustuned` (docs/2910).

## Proof
- Self-check `Ts3Fixes.Fixes.TraitLogicCheck("run")`: pure rows and every dictionary pair, fast answer against EA's clone path.
- Forced repros (queues `force-randomtraitflag-1222.json`, `force-traitlookupfast-1222.json`):
  - `randomtraitflag-force`: inside the gift scope on an NPC, EA's own `IsConflictingTrait` for each trait EA marks not learnable at
    random; off = allowed (would 30701), on = refused (30700).
  - `traitlookupfast-force`: EA's own `DoTraitsConflict` over 3,600 pairs; off = EA's clones (would 30707), on = fast answers (30703)
    with 0 differences from EA's clone path.

## Pre-mortem
- A mod trait without the CanBeLearnedRandomly column gets EA's default for it.
- If a trait pool ran dry because of the flag, EA's loop ends when the list is empty (it removes each pick), so no endless loop.
- Overlap: traitrollconflicts / traitrandomweight (docs/2027) share the scope hooks; NRaas or other third-party code not used.
