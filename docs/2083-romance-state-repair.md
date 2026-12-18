# 2083. Romantic relationships with no romance state, and EA's repair that is never called (`romancestate`)

2026-12-18. Built from code, not yet run in game. Switches `romancestate` (tuning `kRomanceState`) and `romancestatehh`
(`kRomanceStateHh`), both default off. Counters 9940-9949 (registry `fixes-9940`). Code: `mods/ts3fixes/src/RomanceState.cs`,
rule `RomanceStateCore.cs`, self-check `tools/selftest/romancestate`, repro `romancestate-check`.

Claim marks: **[verified]** = read in the decompiled game code; **[inferred]** = our reading, not checked in game.

## 1. The bug

- **What reads the state** [verified]: `Relationship.AreRomantic()` and `WasRomantic()` return false when
  `Relationship.RomanceVisibilityState` is null, whatever the LTR. They have 70 call sites: the Heartbroken check when a
  partner dies (`Sim.cs`), cheating detection (`Relationship.UpdateRomanceStateIfSimIsCheating` needs the state), the
  cheating socials (`SocialTest.CommonCheatingTest`), wishes (DreamsAndPromisesDelegateFunctions, 10) and challenges (11).
- **Where EA makes it** [verified]: `LongTermRelationship.ChangeState` into a romantic LTR (`RomanceAndMarriageRelatedLtrUpdates`
  ends with `UpdateRomanceVisibilityForBrandNewRomance`), but not while travelling (except to the future world);
  `Relationship.ImportContent` only when the saved child exists; `CharacterImportOnGameLoad` only on vacation;
  `MiniSimDescription` travel merges only when both mini flags say IsRomanceActive. `Relationship.CleanSlate` nulls it.
- **EA's repair is dead code** [verified]: `RomanceVisibilityState.EnsureRomanceVisibilityStatesForRomanticLtrs()`
  (makes the state for every romantic LTR without one, and clears invalid action memory) has no caller in any decompiled
  assembly.
- **Clean Slate** [verified]: `RomanceVisibilityState.ExecuteCleanSlateBehavior` (the lifetime reward, from `HudModel`)
  ends with `relationship.RomanceVisibilityState.Cleanup()` on the spouse relationship with no null check, so a spouse
  relationship without a state throws there, after `ResetReputationStatistics` ran and before EA rebuilds the state.
- **How often** [inferred, unknown]: old saves, travel-time LTR changes and imports with no child are the paths. The census
  below measures it; nothing is claimed about frequency before a run.

## 2. The fix

- **Census** (no switch, read-only): one sim-minute after each world load (the active household is known then) every
  romantic pair is counted once (from Sim A's table): with no state, and of those with a household, selected or
  unknown-scope Sim. One line: `romancestate census: romantic pairs N, without a romance state M (K with a household Sim); mode ...`.
- `romancestate`: for each such pair with no household Sim, EA's own `Relationship.UpdateRomanceVisibilityForBrandNewRomance`
  (the call EA's repair makes per relationship).
- `romancestatehh`: EA's whole repair, `EnsureRomanceVisibilityStatesForRomanticLtrs`, household couples included (it
  adds the state to their saved relationships, hence its own switch); and Clean Slate first makes EA's state on a spouse
  relationship that has none, then EA's body runs unchanged.
- Notices: `UpdateRomanceVisibilityForBrandNewRomance` asks `UpdateSimReputation(sim, notify: true)`; while our repair
  runs the hook passes notify false (counted), so no reputation TNS appears at load. Every other call passes through.
- EA's repair can mark an existing second romance as Cheating (EA's own rule for a brand-new romance) [verified]; that is
  EA's behaviour once the state exists and is not changed here. The Tutorialette lesson trigger is left to EA.
- simler90 Core changes `UpdateSimReputation` (docs/data/mod-method-diff.csv); our hook only changes the argument while
  our pass runs and calls the body in place (theirs or EA's). It changes none of the other methods used here.

## 3. Counters

[9940] passes, [9941] romantic pairs (last pass), [9942] of them without a state, [9943] of those with a household Sim,
[9944] states made (`romancestate`), [9945] EA whole-pass calls, [9946] Clean Slate states made, [9947] errors,
[9948] notices suppressed, [9949] would make (switches off, last pass). Status: `Ts3Fixes.Fixes.RomanceStateCheck`;
`RomanceStatePassNow` runs the pass at once (repro).

## 4. Proof needed

1. Census on a fresh Sunset Valley and on a long-played save (switches off): is [9942] above 0?
2. If so, `romancestate` on: [9944] equals the off arm's would; the next pass shows them gone; 0 script errors.
3. Clean Slate with `romancestatehh` on a married Sim whose spouse relationship has no state: no ScriptError, [9946] +1.
